// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Popups;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Refills a shuttle turret when a matching ship turret ammo item is used on it.
/// </summary>
public sealed class ShuttleTurretAmmoSystem : EntitySystem
{
    [Dependency] private readonly GunSystem _gun = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly IComponentFactory _components = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    private readonly Dictionary<string, EntProtoId> _ammoByTurret = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ShuttleTurretComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);

        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.TryGetComponent<ShuttleTurretAmmoComponent>(out var ammo, _components))
                _ammoByTurret.TryAdd(ammo.Turret.Id, proto.ID);
        }
    }

    private void OnGetVerbs(Entity<ShuttleTurretComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null)
            return;

        if (!TryComp<BasicEntityAmmoProviderComponent>(ent, out var provider) ||
            provider.Count is not > 0 ||
            !TryGetAmmoPrototype(ent.Owner, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("shuttle-turret-ammo-unload"),
            Category = VerbCategory.Eject,
            Priority = 1,
            Act = () => TryUnloadAmmo(ent.Owner, user),
        });
    }

    /// <summary>
    /// Removes a basic ammo supply from the turret into the user's hand, pausing its self-recharge.
    /// </summary>
    public bool TryUnloadAmmo(EntityUid target, EntityUid user)
    {
        if (!TryComp<BasicEntityAmmoProviderComponent>(target, out var provider) ||
            provider.Count is not > 0 ||
            !TryGetAmmoPrototype(target, out var ammoProto))
            return false;

        var spawned = Spawn(ammoProto, Transform(target).Coordinates);
        if (TryComp<ShuttleTurretAmmoComponent>(spawned, out var spawnedAmmo))
            spawnedAmmo.AmmoCount = provider.Count;
        _hands.PickupOrDrop(user, spawned, checkActionBlocker: false);

        _gun.UpdateBasicEntityAmmoCount((target, provider), 0);
        if (TryComp<RechargeBasicEntityAmmoComponent>(target, out var recharge))
        {
            recharge.NextCharge = null;
            Dirty(target, recharge);
        }

        _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-unloaded", ("turret", Name(target))), target, user);
        return true;
    }

    private bool TryGetAmmoPrototype(EntityUid turret, out EntProtoId proto)
    {
        proto = default;
        var id = MetaData(turret).EntityPrototype?.ID;
        return id != null && _ammoByTurret.TryGetValue(id, out proto);
    }

    private void OnInteractUsing(Entity<ShuttleTurretComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<ShuttleTurretAmmoComponent>(args.Used, out var ammo))
            return;

        // Match the base turret prototype, not tier or upgrade state.
        if (MetaData(ent).EntityPrototype?.ID != ammo.Turret.Id)
            return;

        args.Handled = true;
        if (!TryRefill(ent, ammo))
        {
            _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-full", ("turret", Name(ent))), ent, args.User);
            return;
        }

        if (ammo.AmmoCount is not > 0)
            QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-refilled", ("turret", Name(ent))), ent, args.User);
    }

    /// <summary>
    /// Refills one turret from an ammo item. Used by both direct use and the ammo silo.
    /// A partially extracted item keeps its leftover rounds in AmmoCount (null or 0 means spent).
    /// </summary>
    public bool TryRefillFromAmmo(EntityUid target, EntityUid ammoItem)
    {
        if (!TryComp<ShuttleTurretAmmoComponent>(ammoItem, out var ammo))
            return false;

        if (MetaData(target).EntityPrototype?.ID != ammo.Turret.Id)
            return false;

        return TryRefill(target, ammo);
    }

    private bool TryRefill(EntityUid target, ShuttleTurretAmmoComponent ammo)
    {
        if (TryComp<MagazineAmmoProviderComponent>(target, out _))
        {
            if (_gun.GetMagazineEntity(target) is not { } magazine)
            {
                if (ammo.Magazine is not { } proto)
                    return false;

                var spawned = Spawn(proto, Transform(target).Coordinates);
                if (!_slots.TryInsert(target, SharedGunSystem.MagazineSlot, spawned, null))
                {
                    QueueDel(spawned);
                    return false;
                }

                if (TryComp<BallisticAmmoProviderComponent>(spawned, out var spawnedBallistic))
                    _gun.RefillBallisticAmmo((spawned, spawnedBallistic));

                return true;
            }

            if (TryComp<BallisticAmmoProviderComponent>(magazine, out var ballistic) &&
                ballistic.Proto is not null && ballistic.Count < ballistic.Capacity)
            {
                _gun.RefillBallisticAmmo((magazine, ballistic));
                return true;
            }

            // An empty cartridge has no proto: replace it with the supplied cartridge.
            if (TryComp<BallisticAmmoProviderComponent>(magazine, out var emptyBallistic) &&
                emptyBallistic.Proto is null && ammo.Magazine is { } replacement)
            {
                if (!_slots.TryEject(target, SharedGunSystem.MagazineSlot, null, out var ejected, doAfter: false) ||
                    ejected is not { } old)
                    return false;

                QueueDel(old);
                var spawned = Spawn(replacement, Transform(target).Coordinates);
                if (!_slots.TryInsert(target, SharedGunSystem.MagazineSlot, spawned, null))
                {
                    QueueDel(spawned);
                    return false;
                }

                if (TryComp<BallisticAmmoProviderComponent>(spawned, out var spawnedBallistic))
                    _gun.RefillBallisticAmmo((spawned, spawnedBallistic));

                return true;
            }

            return false;
        }

        if (TryComp<BasicEntityAmmoProviderComponent>(target, out var provider))
        {
            if (provider.Capacity is not { } capacity)
                return false;

            var current = provider.Count ?? 0;
            var partial = ammo.AmmoCount is not null;
            var supplied = ammo.AmmoCount ?? capacity;
            var amount = Math.Min(supplied, capacity - current);
            if (amount <= 0)
                return false;

            if (!_gun.UpdateBasicEntityAmmoCount((target, provider), current + amount))
                return false;

            // Extracted belts keep their leftover rounds; fresh trade supplies are used up.
            ammo.AmmoCount = partial ? supplied - amount : 0;
            return true;
        }

        if (TryComp<BatteryComponent>(target, out var battery))
        {
            if (_battery.IsFull((target, battery)))
                return false;

            _battery.SetCharge((target, battery), battery.MaxCharge);
            return true;
        }

        if (TryComp<MaterialAmmoProviderComponent>(target, out var materialAmmo) &&
            TryComp<MaterialStorageComponent>(target, out var storage))
        {
            var limit = storage.StorageLimit ?? int.MaxValue;
            var current = _materialStorage.GetMaterialAmount(target, materialAmmo.Material, storage);
            var amount = Math.Min(ammo.MaterialAmount, limit - current);
            if (amount <= 0)
                return false;

            return _materialStorage.TryChangeMaterialAmount(target, materialAmmo.Material, amount, storage);
        }

        return false;
    }
}
