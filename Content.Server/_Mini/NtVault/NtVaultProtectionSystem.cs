// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Emag.Components;
using Content.Shared.Humanoid;
using Content.Shared.Item;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;

namespace Content.Server._Mini.NtVault;

/// <summary>
/// Snapshots an NT bluespace vault at spawn and checks at event end that it was neither
/// breached (vault doors/walls/windows) nor looted (items taken off the grid or carried).
/// </summary>
public sealed class NtVaultProtectionSystem : EntitySystem
{
    private const string VaultDoorProto = "HighSecArmoryLocked";

    [Dependency] private readonly PayrollSystem _payroll = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DoorComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
    }

    private void OnBeforeDoorOpened(EntityUid uid, DoorComponent component, BeforeDoorOpenedEvent args)
    {
        if (Transform(uid).GridUid is not { } grid ||
            MetaData(uid).EntityPrototype?.ID != VaultDoorProto ||
            !TryComp<NtVaultProtectionComponent>(grid, out var vault))
            return;

        vault.Breached = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<NtVaultProtectionComponent>();
        while (query.MoveNext(out var uid, out var vault))
        {
            if (!vault.SnapshotTaken)
                TakeSnapshot(uid, vault);
        }
    }

    private void TakeSnapshot(EntityUid grid, NtVaultProtectionComponent vault)
    {
        vault.SnapshotTaken = true;
        var query = EntityQueryEnumerator<TransformComponent>();
        while (query.MoveNext(out var uid, out var xform))
        {
            if (xform.GridUid != grid)
                continue;

            var proto = MetaData(uid).EntityPrototype?.ID;
            if (HasComp<ItemComponent>(uid))
            {
                vault.Loot.Add(uid);
                if (TryComp<StackComponent>(uid, out var stack))
                    vault.Stacks.Add((uid, stack.Count));
                continue;
            }

            if (proto == VaultDoorProto || IsVaultStructure(proto))
                vault.Structures.Add(uid);
        }
    }

    private static bool IsVaultStructure(string? proto)
    {
        if (string.IsNullOrEmpty(proto))
            return false;

        return proto.Contains("Wall", StringComparison.Ordinal) ||
               proto.Contains("Window", StringComparison.Ordinal) ||
               proto.Contains("Grille", StringComparison.Ordinal) ||
               proto.Contains("Shutter", StringComparison.Ordinal) ||
               proto.Contains("BlastDoor", StringComparison.Ordinal);
    }

    /// <summary>Called before the event removes the vault grid.</summary>
    public void EvaluateVault(EntityUid grid, NtVaultProtectionComponent vault)
    {
        if (vault.Evaluated)
            return;

        vault.Evaluated = true;
        if (vault.SnapshotTaken == false)
            TakeSnapshot(grid, vault);

        if (IsBreached(vault) || IsLooted(grid, vault))
            return;

        var assetName = MetaData(grid).EntityName;
        if (string.IsNullOrWhiteSpace(assetName))
            assetName = Loc.GetString("station-event-bluespace-name-SecureNTVault");

        _payroll.RewardProtectedVault(vault.Reward, assetName);
    }

    private bool IsBreached(NtVaultProtectionComponent vault)
    {
        if (vault.Breached)
            return true;

        foreach (var uid in vault.Structures)
        {
            if (!Exists(uid) || TerminatingOrDeleted(uid) || HasComp<EmaggedComponent>(uid))
                return true;
        }

        return false;
    }

    private bool IsLooted(EntityUid grid, NtVaultProtectionComponent vault)
    {
        foreach (var (uid, initial) in vault.Stacks)
        {
            if (!Exists(uid) || TerminatingOrDeleted(uid) ||
                !TryComp<StackComponent>(uid, out var stack) || stack.Count < initial)
                return true;
        }

        foreach (var uid in vault.Loot)
        {
            if (!Exists(uid) || TerminatingOrDeleted(uid))
                return true;
            if (IsCarried(uid) || !IsOnGrid(uid, grid))
                return true;
        }

        return false;
    }

    private bool IsCarried(EntityUid uid)
    {
        var current = uid;
        for (var i = 0; i < 32; i++)
        {
            if (HasComp<MobStateComponent>(current) || HasComp<MindContainerComponent>(current) ||
                HasComp<HumanoidAppearanceComponent>(current))
                return true;

            if (!TryComp<TransformComponent>(current, out var xform) || xform.ParentUid == current)
                return false;

            current = xform.ParentUid;
        }

        return false;
    }

    private bool IsOnGrid(EntityUid uid, EntityUid grid)
    {
        var current = uid;
        for (var i = 0; i < 32; i++)
        {
            if (!TryComp<TransformComponent>(current, out var xform) || xform.ParentUid == current)
                return false;

            if (xform.ParentUid == grid)
                return true;

            current = xform.ParentUid;
        }

        return false;
    }
}
