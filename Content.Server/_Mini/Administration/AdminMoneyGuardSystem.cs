// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Storage.Components;
using Content.Shared.Administration;
using Content.Shared.Cargo.Components;
using Content.Shared.Containers;
using Content.Shared.Database;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Placement;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Administration;

/// <summary>
/// Blocks active administrators from spawning money with admin tools and logs such attempts.
/// </summary>
public sealed class AdminMoneyGuardSystem : EntitySystem
{
    [Dependency] private readonly IAdminManager _admins = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly ISharedPlayerManager _players = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;

    // Credit stacks are already protected by CashComponent; the rest are in-game currencies.
    private static readonly HashSet<string> MoneyStackTypes = new()
    {
        "Credit",
        "Telecrystal",
        "Doubloon",
        "FrontierUplinkCoin",
    };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlacementEntityEvent>(OnEntityPlacement);
    }

    private void OnEntityPlacement(PlacementEntityEvent ev)
    {
        if (ev.PlacementEventAction != PlacementEventAction.Create || ev.PlacerNetUserId is not { } userId)
            return;

        if (!_players.TryGetSessionById(userId, out var session))
            return;

        if (!IsRestrictedAdmin(session))
            return;

        var removed = new List<EntityUid>();
        foreach (var change in ev.Entities)
        {
            if (change.Entity is not { Valid: true } entity || !Exists(entity) || !IsMoney(entity))
                continue;

            removed.Add(entity);
            QueueDel(entity);
        }

        if (removed.Count == 0)
            return;

        var message = Loc.GetString("admin-money-guard-spawn");
        _chat.DispatchServerMessage(session, message, suppressLog: true);
        _popup.PopupCursor(message, session, PopupType.LargeCaution);

        var names = new List<string>(removed.Count);
        foreach (var entity in removed)
            names.Add(ToPrettyString(entity).ToString());

        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{session.Name} tried to spawn blocked money entities ({removed.Count}): {string.Join(", ", names)}. The entities were deleted by the admin money guard.");
    }

    internal bool IsRestrictedAdmin(ICommonSession? session) =>
        session != null &&
        _admins.GetAdminData(session) != null &&
        !_admins.HasAdminFlag(session, AdminFlags.Host);

    internal void LogBlockedCommand(ICommonSession? session, string command, string detail)
    {
        if (session == null)
            return;

        _adminLog.Add(LogType.Action, LogImpact.High,
            $"{session.Name} was blocked by the admin money guard in {command}: {detail}");
    }

    internal bool IsMoney(EntityUid entity)
    {
        if (!Exists(entity))
            return false;

        return IsMoney(entity, new HashSet<EntityUid>());
    }

    private bool IsMoney(EntityUid entity, HashSet<EntityUid> visited)
    {
        if (!Exists(entity))
            return false;

        if (!visited.Add(entity))
            return false;

        if (HasComp<CashComponent>(entity) || HasComp<CounterfeitComponent>(entity))
            return true;

        if (TryComp<StackComponent>(entity, out var stack) && MoneyStackTypes.Contains(stack.StackTypeId.Id))
            return true;

        if (TryComp<SpawnItemsOnUseComponent>(entity, out var spawn) && ItemsSpawnMoney(spawn.Items, new HashSet<string>()))
            return true;

        if (TryComp<ContainerManagerComponent>(entity, out var containers))
        {
            foreach (var container in containers.Containers.Values)
            {
                foreach (var contained in container.ContainedEntities)
                {
                    if (IsMoney(contained, visited))
                        return true;
                }
            }
        }

        if (MetaData(entity).EntityPrototype is { } proto && IsMoneyPrototype(proto.ID, new HashSet<string>()))
            return true;

        return false;
    }

    internal bool IsMoneyPrototype(string prototypeId) =>
        IsMoneyPrototype(prototypeId, new HashSet<string>());

    private bool IsMoneyPrototype(string prototypeId, HashSet<string> visited)
    {
        if (!visited.Add(prototypeId))
            return false;

        if (!_prototypes.TryIndex<EntityPrototype>(prototypeId, out var proto))
            return false;

        if (proto.HasComp<CashComponent>(_componentFactory) ||
            proto.HasComp<CounterfeitComponent>(_componentFactory))
            return true;

        if (proto.TryComp<StackComponent>(out var stack, _componentFactory) &&
            MoneyStackTypes.Contains(stack.StackTypeId.Id))
            return true;

        if (proto.TryComp<SpawnItemsOnUseComponent>(out var spawn, _componentFactory) &&
            ItemsSpawnMoney(spawn.Items, visited))
            return true;

        if (proto.TryComp<ContainerFillComponent>(out var containerFill, _componentFactory))
        {
            foreach (var ids in containerFill.Containers.Values)
            {
                foreach (var id in ids)
                {
                    if (IsMoneyPrototype(id.Id, visited))
                        return true;
                }
            }
        }

#pragma warning disable CS0618
        if (proto.TryComp<StorageFillComponent>(out var storageFill, _componentFactory))
        {
            foreach (var content in storageFill.Contents)
            {
                if (content.PrototypeId is { } id && IsMoneyPrototype(id.Id, visited))
                    return true;
            }
        }
#pragma warning restore CS0618

        return false;
    }

    private bool ItemsSpawnMoney(IEnumerable<EntitySpawnEntry> items, HashSet<string> visited)
    {
        foreach (var item in items)
        {
            if (item.PrototypeId is { } id && IsMoneyPrototype(id.Id, visited))
                return true;
        }

        return false;
    }

    internal bool StartingGearHasMoney(string gearId)
    {
        if (!_prototypes.TryIndex<StartingGearPrototype>(gearId, out var gear))
            return false;

        return StartingGearHasMoney(gear);
    }

    private bool StartingGearHasMoney(StartingGearPrototype gear)
    {
        foreach (var id in gear.Equipment.Values)
        {
            if (IsMoneyPrototype(id.Id))
                return true;
        }

        foreach (var id in gear.Inhand)
        {
            if (IsMoneyPrototype(id.Id))
                return true;
        }

        foreach (var ids in gear.Storage.Values)
        {
            foreach (var id in ids)
            {
                if (IsMoneyPrototype(id.Id))
                    return true;
            }
        }

        return false;
    }
}
