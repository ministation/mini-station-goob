// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Power.Components;
using Content.Shared.Examine;
using Content.Shared.Materials;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Timing;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Keeps anchored shuttle turrets on the silo's grid topped up from matching ammo items in its storage.
/// </summary>
public sealed class ShuttleAmmoSiloSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ShuttleTurretAmmoSystem _turretAmmo = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;

    private const string PlasmaTurret = "MiniShuttlePlasma";
    private const string PlasmaMaterial = "Plasma";
    private const int PlasmaPerSheet = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleAmmoSiloComponent, ExaminedEvent>(OnExamined);
    }

    private void OnExamined(Entity<ShuttleAmmoSiloComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<StorageComponent>(ent, out var storage))
            return;

        args.PushMarkup(Loc.GetString("shuttle-ammo-silo-examine", ("count", storage.Container.ContainedEntities.Count)));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ShuttleAmmoSiloComponent, StorageComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var silo, out var storage, out var xform))
        {
            if (TerminatingOrDeleted(uid) || silo.NextRefill > _timing.CurTime)
                continue;

            silo.NextRefill = _timing.CurTime + TimeSpan.FromSeconds(silo.RefillInterval);

            if (xform.GridUid is not { } gridUid ||
                !TryComp<ApcPowerReceiverComponent>(uid, out var receiver) ||
                !receiver.Powered)
                continue;

            RefillTurrets(storage, gridUid);
        }
    }

    /// <summary>
    /// Feeds one matching ammo item into every anchored turret of that prototype on the grid.
    /// A partially used item stays in storage for the next turret or tick.
    /// </summary>
    private void RefillTurrets(StorageComponent storage, EntityUid gridUid)
    {
        // Storage can change while items are consumed, so keep a local copy.
        var available = storage.Container.ContainedEntities.ToList();
        if (available.Count == 0)
            return;

        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var turret, out _, out var turretXform))
        {
            if (!turretXform.Anchored || turretXform.GridUid != gridUid || TerminatingOrDeleted(turret))
                continue;

            var turretProto = MetaData(turret).EntityPrototype?.ID;
            if (turretProto == null)
                continue;

            var refilled = false;
            for (var i = 0; i < available.Count; i++)
            {
                var ammoItem = available[i];
                if (TerminatingOrDeleted(ammoItem) || EntityManager.IsQueuedForDeletion(ammoItem))
                {
                    available.RemoveAt(i--);
                    continue;
                }

                if (!TryComp<ShuttleTurretAmmoComponent>(ammoItem, out var ammo) || ammo.Turret.Id != turretProto)
                    continue;

                if (!_turretAmmo.TryRefillFromAmmo(turret, ammoItem))
                    continue;

                if (ammo.AmmoCount is not > 0)
                {
                    QueueDel(ammoItem);
                    available.RemoveAt(i);
                }

                refilled = true;
                break;
            }

            // The plasma cannon is fed by plasma sheets rather than an ammo item.
            if (!refilled && turretProto == PlasmaTurret)
            {
                for (var i = 0; i < available.Count; i++)
                {
                    var sheet = available[i];
                    if (TerminatingOrDeleted(sheet) || EntityManager.IsQueuedForDeletion(sheet))
                    {
                        available.RemoveAt(i--);
                        continue;
                    }

                    if (!IsPlasmaSheet(sheet) || !TryRefillPlasma(turret, sheet))
                        continue;

                    if (TerminatingOrDeleted(sheet) || EntityManager.IsQueuedForDeletion(sheet))
                        available.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private bool IsPlasmaSheet(EntityUid uid)
    {
        var id = MetaData(uid).EntityPrototype?.ID;
        return id != null && id.StartsWith("SheetPlasma", StringComparison.Ordinal);
    }

    /// <summary>
    /// Spends one plasma sheet (100 plasma) to top up a plasma cannon by one sheet.
    /// </summary>
    private bool TryRefillPlasma(EntityUid turret, EntityUid sheet)
    {
        if (!TryComp<MaterialStorageComponent>(turret, out var storage) ||
            !TryComp<MaterialAmmoProviderComponent>(turret, out var provider) ||
            provider.Material.Id != PlasmaMaterial ||
            !TryComp<StackComponent>(sheet, out var stack) ||
            stack.Count <= 0)
            return false;

        var limit = storage.StorageLimit ?? int.MaxValue;
        var current = _materialStorage.GetMaterialAmount(turret, PlasmaMaterial, storage);
        if (current + PlasmaPerSheet > limit)
            return false;

        if (!_materialStorage.TryChangeMaterialAmount(turret, PlasmaMaterial, PlasmaPerSheet, storage))
            return false;

        _stack.TryUse((sheet, stack), 1);
        return true;
    }
}
