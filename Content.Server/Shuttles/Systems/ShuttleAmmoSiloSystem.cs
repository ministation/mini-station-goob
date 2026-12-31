// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Power.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Keeps anchored shuttle turrets on the silo's grid topped up from matching ammo items in its storage
/// and shows its contents in an ore-silo style window instead of a storage grid.
/// </summary>
public sealed class ShuttleAmmoSiloSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ShuttleTurretAmmoSystem _turretAmmo = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;
    [Dependency] private readonly SharedStorageSystem _storage = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly GunSystem _gun = default!;

    private const string PlasmaTurret = "MiniShuttlePlasma";
    private const string PlasmaMaterial = "Plasma";
    private const int PlasmaPerSheet = 100;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleAmmoSiloComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ShuttleAmmoSiloComponent, BeforeActivatableUIOpenEvent>(OnBeforeUiOpen);
        SubscribeLocalEvent<ShuttleAmmoSiloComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ShuttleAmmoSiloComponent, ShuttleAmmoSiloEjectMessage>(OnEjectMessage);
    }

    private void OnExamined(Entity<ShuttleAmmoSiloComponent> ent, ref ExaminedEvent args)
    {
        if (!TryComp<StorageComponent>(ent, out var storage))
            return;

        args.PushMarkup(Loc.GetString("shuttle-ammo-silo-examine", ("count", storage.Container.ContainedEntities.Count)));
    }

    private void OnBeforeUiOpen(EntityUid uid, ShuttleAmmoSiloComponent component, BeforeActivatableUIOpenEvent args)
    {
        UpdateUi(uid, component);
    }

    private void OnInteractUsing(Entity<ShuttleAmmoSiloComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StorageComponent>(ent, out var storage))
            return;

        if (!HasComp<ShuttleTurretAmmoComponent>(args.Used) && !IsPlasmaSheet(args.Used))
            return;

        args.Handled = true;
        var itemName = Name(args.Used);
        if (!_storage.PlayerInsertHeldEntity((ent.Owner, storage), args.User))
            return;

        _popup.PopupEntity(Loc.GetString("shuttle-ammo-silo-inserted", ("item", itemName)), ent.Owner, args.User);
        UpdateUi(ent.Owner, ent.Comp);
    }

    private void OnEjectMessage(Entity<ShuttleAmmoSiloComponent> ent, ref ShuttleAmmoSiloEjectMessage args)
    {
        if (!args.Actor.Valid || !TryComp<StorageComponent>(ent, out var storage))
            return;

        if (!TryGetEntity(args.Item, out var item) || item is not { } itemUid || TerminatingOrDeleted(itemUid) ||
            !storage.Container.Contains(itemUid))
            return;

        if (!_containers.TryRemoveFromContainer(itemUid, true))
            return;

        _hands.PickupOrDrop(args.Actor, itemUid, checkActionBlocker: false);
        UpdateUi(ent.Owner, ent.Comp);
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
            if (_ui.IsUiOpen(uid, ShuttleAmmoSiloUiKey.Key))
                UpdateUi(uid, silo);
        }
    }

    private void UpdateUi(EntityUid uid, ShuttleAmmoSiloComponent? silo = null)
    {
        if (!TryComp<StorageComponent>(uid, out var storage))
            return;

        var items = new List<ShuttleAmmoSiloItemEntry>();
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (TerminatingOrDeleted(item))
                continue;

            var proto = MetaData(item).EntityPrototype?.ID ?? string.Empty;
            items.Add(new ShuttleAmmoSiloItemEntry(GetNetEntity(item), proto, Name(item), DescribeItem(item)));
        }

        var turrets = new List<string>();
        if (Transform(uid).GridUid is { } gridUid)
        {
            var query = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
            while (query.MoveNext(out var turret, out _, out var xform))
            {
                if (TerminatingOrDeleted(turret) || !xform.Anchored || xform.GridUid != gridUid)
                    continue;

                var count = _gun.GetAmmoCount(turret);
                var capacity = _gun.GetAmmoCapacity(turret);
                turrets.Add(Loc.GetString("shuttle-ammo-silo-ui-turret",
                    ("name", Name(turret)), ("count", count), ("capacity", capacity)));
            }

            turrets.Sort(StringComparer.CurrentCulture);
        }

        _ui.SetUiState(uid, ShuttleAmmoSiloUiKey.Key, new ShuttleAmmoSiloBuiState(items, turrets));
    }

    private string DescribeItem(EntityUid item)
    {
        if (TryComp<ShuttleTurretAmmoComponent>(item, out var ammo))
        {
            var key = ammo.Turret.Id switch
            {
                "MiniShuttleMachineGun" => "shuttle-ammo-silo-ui-rounds",
                "MiniShuttleAutocannon" or "MiniShuttleRailgun" => "shuttle-ammo-silo-ui-shells",
                "MiniShuttleRocket" => "shuttle-ammo-silo-ui-rockets",
                _ => "shuttle-ammo-silo-ui-units",
            };
            return Loc.GetString(key, ("count", ammo.AmmoCount));
        }

        if (TryComp<StackComponent>(item, out var stack))
            return Loc.GetString("shuttle-ammo-silo-ui-sheets", ("count", stack.Count));

        return string.Empty;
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
