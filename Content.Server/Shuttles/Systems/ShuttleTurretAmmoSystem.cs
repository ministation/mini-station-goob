// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Ranged.Components;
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
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    private readonly Dictionary<string, EntProtoId> _ammoByTurret = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ShuttleTurretComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<ShuttleTurretAmmoComponent, ExaminedEvent>(OnExamined);

        foreach (var proto in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.TryGetComponent<ShuttleTurretAmmoComponent>(out var ammo, _components))
                _ammoByTurret.TryAdd(ammo.Turret.Id, proto.ID);
        }
    }

    private void OnExamined(Entity<ShuttleTurretAmmoComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        if (_prototypes.TryIndex(ent.Comp.Turret, out var turretProto) &&
            turretProto.TryGetComponent<BatteryAmmoProviderComponent>(out var battery, _components))
        {
            var charge = MathF.Round(ent.Comp.AmmoCount * battery.FireCost);
            args.PushMarkup(Loc.GetString("shuttle-turret-ammo-examine-battery",
                ("color", "yellow"),
                ("count", ent.Comp.AmmoCount),
                ("charge", $"{charge:0}")));
            return;
        }

        var key = ent.Comp.Turret.Id switch
        {
            "MiniShuttleMachineGun" => "shuttle-turret-ammo-examine-rounds",
            "MiniShuttleAutocannon" or "MiniShuttleRailgun" => "shuttle-turret-ammo-examine-shells",
            "MiniShuttleRocket" => "shuttle-turret-ammo-examine-rockets",
            _ => "shuttle-turret-ammo-examine-ammo",
        };
        args.PushMarkup(Loc.GetString(key, ("count", ent.Comp.AmmoCount)));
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
        {
            spawnedAmmo.AmmoCount = provider.Count ?? 0;
            Dirty(spawned, spawnedAmmo);
        }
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
        if (!TryRefill(ent, args.Used, ammo))
        {
            _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-full", ("turret", Name(ent))), ent, args.User);
            return;
        }

        if (ammo.AmmoCount <= 0)
            QueueDel(args.Used);
        _popup.PopupEntity(Loc.GetString("shuttle-turret-ammo-refilled", ("turret", Name(ent))), ent, args.User);
    }

    /// <summary>
    /// Refills one turret from an ammo item. Used by both direct use and the ammo silo.
    /// A partially used item keeps its leftover units in AmmoCount.
    /// </summary>
    public bool TryRefillFromAmmo(EntityUid target, EntityUid ammoItem)
    {
        if (!TryComp<ShuttleTurretAmmoComponent>(ammoItem, out var ammo))
            return false;

        if (MetaData(target).EntityPrototype?.ID != ammo.Turret.Id)
            return false;

        return TryRefill(target, ammoItem, ammo);
    }

    private bool TryRefill(EntityUid target, EntityUid ammoItem, ShuttleTurretAmmoComponent ammo)
    {
        if (ammo.AmmoCount <= 0)
            return false;

        if (TryComp<BasicEntityAmmoProviderComponent>(target, out var provider))
        {
            if (provider.Capacity is not { } capacity)
                return false;

            var current = provider.Count ?? 0;
            var amount = Math.Min(ammo.AmmoCount, capacity - current);
            if (amount <= 0)
                return false;

            if (!_gun.UpdateBasicEntityAmmoCount((target, provider), current + amount))
                return false;

            ammo.AmmoCount -= amount;
            Dirty(ammoItem, ammo);
            return true;
        }

        if (TryComp<BatteryComponent>(target, out var battery) &&
            TryComp<BatteryAmmoProviderComponent>(target, out var batteryProvider) &&
            batteryProvider.FireCost > 0f)
        {
            var currentCharge = _battery.GetCharge((target, battery));
            var missingCharge = battery.MaxCharge - currentCharge;
            if (missingCharge <= 0f)
                return false;

            var missingShots = (int) MathF.Ceiling(missingCharge / batteryProvider.FireCost);
            var shots = Math.Min(ammo.AmmoCount, missingShots);
            if (shots <= 0)
                return false;

            var charge = MathF.Min(battery.MaxCharge,
                currentCharge + shots * batteryProvider.FireCost);
            _battery.SetCharge((target, battery), charge);
            ammo.AmmoCount -= shots;
            Dirty(ammoItem, ammo);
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

            if (!_materialStorage.TryChangeMaterialAmount(target, materialAmmo.Material, amount, storage))
                return false;

            ammo.AmmoCount--;
            Dirty(ammoItem, ammo);
            return true;
        }

        return false;
    }
}
