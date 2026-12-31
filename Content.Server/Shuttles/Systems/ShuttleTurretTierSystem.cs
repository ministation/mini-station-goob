// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Components;
using Content.Shared.Examine;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared._Mono.SpaceArtillery;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Weapons.Ranged.Systems;
using Robust.Shared.Prototypes;

namespace Content.Server.Shuttles.Systems;

/// <summary>Base turret prototype and tier projectile prototypes for one turret family.</summary>
public readonly record struct ShuttleTurretFamily(string Turret, string? BaseProjectile, string? Mk2Projectile, string? Mk3Projectile);

/// <summary>Shared armament tier rules for the shipyard and the runtime turret tier system.</summary>
public static class ShuttleTurretTiers
{
    public const int MaxTier = 3;
    public const int Mk2Credits = 10_000;
    public const int Mk3Credits = 20_000;

    public static readonly ShuttleTurretFamily[] Families =
    {
        new("MiniShuttleMachineGun", "BulletShuttleMachineGun", "BulletShuttleMachineGunMk2", "BulletShuttleMachineGunMk3"),
        new("MiniShuttleLaser", "BulletShuttleLaser", "BulletShuttleLaserMk2", "BulletShuttleLaserMk3"),
        new("MiniShuttleIon", "BulletShuttleIon", "BulletShuttleIonMk2", "BulletShuttleIonMk3"),
        // The grenade launcher fires ordinary grenade cartridges; its tier scales the spawned grenade.
        new("MiniShuttleGrenade", null, null, null),
        new("MiniShuttleAutocannon", "BulletShuttleAutocannon", "BulletShuttleAutocannonMk2", "BulletShuttleAutocannonMk3"),
        new("MiniShuttleRailgun", "BulletShuttleRailgun", "BulletShuttleRailgunMk2", "BulletShuttleRailgunMk3"),
        new("MiniShuttlePlasma", "BulletShuttlePlasma", "BulletShuttlePlasmaMk2", "BulletShuttlePlasmaMk3"),
        new("MiniShuttleRocket", "BulletGrenadeShuttleRocket", "BulletGrenadeShuttleRocketMk2", "BulletGrenadeShuttleRocketMk3"),
    };

    public static bool IsTurretPrototype(string? prototypeId)
    {
        foreach (var family in Families)
        {
            if (family.Turret == prototypeId)
                return true;
        }

        return false;
    }

    public static bool TryGetFamily(string? turretPrototypeId, out ShuttleTurretFamily family)
    {
        foreach (var candidate in Families)
        {
            if (candidate.Turret == turretPrototypeId)
            {
                family = candidate;
                return true;
            }
        }

        family = default;
        return false;
    }

    public static bool TryGetFamilyByProjectile(EntProtoId? projectile, out ShuttleTurretFamily family)
    {
        var id = projectile?.Id;
        if (id == null)
        {
            family = default;
            return false;
        }

        foreach (var candidate in Families)
        {
            if (candidate.BaseProjectile == id || candidate.Mk2Projectile == id || candidate.Mk3Projectile == id)
            {
                family = candidate;
                return true;
            }
        }

        family = default;
        return false;
    }

    /// <summary>Credits paid to raise a single turret to the given tier.</summary>
    public static int UpgradeCredits(int tier) => tier switch
    {
        2 => Mk2Credits,
        3 => Mk3Credits,
        _ => 0,
    };

    /// <summary>Credits invested in a single turret at the given tier.</summary>
    public static int InvestedCredits(int tier) => tier switch
    {
        2 => Mk2Credits,
        3 => Mk2Credits + Mk3Credits,
        _ => 0,
    };
}

/// <summary>Applies turret armament tiers to visuals and ammo providers.</summary>
public sealed class ShuttleTurretTierSystem : EntitySystem
{
    private const string GrenadeTurret = "MiniShuttleGrenade";
    private const string DefaultGrenadeMagazine = "MagazineGrenadeFrag";
    private const float Mk2Scale = 1.25f;
    private const float Mk3Scale = 1.5f;

    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly GunSystem _gun = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly SharedMaterialStorageSystem _materialStorage = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly ItemSlotsSystem _slots = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly ShuttleTurretLoadSystem _turretLoad = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, ComponentStartup>(OnTurretStartup);
        SubscribeLocalEvent<ShuttleTurretComponent, ExaminedEvent>(OnTurretExamined);
        SubscribeLocalEvent<GunComponent, AmmoShotEvent>(OnTurretShot);
    }

    private void OnTurretExamined(Entity<ShuttleTurretComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.SpeedPenalty > 0f)
        {
            args.PushMarkup(Loc.GetString("shuttle-turret-examine-speed-penalty",
                ("speed", $"{ent.Comp.SpeedPenalty:0.##}")));
        }

        if (TryComp<ShuttleTurretTierComponent>(ent, out var tier) && tier.Tier > 1)
        {
            args.PushMarkup(Loc.GetString("shuttle-turret-examine-tier",
                ("tier", tier.Tier >= 3 ? "Mk III" : "Mk II")));
        }
    }

    // ComponentStartup also runs for recalled ships saved with mapInit: true, unlike MapInitEvent.
    private void OnTurretStartup(Entity<ShuttleTurretComponent> ent, ref ComponentStartup args)
    {
        var tier = TryComp<ShuttleTurretTierComponent>(ent, out var tierComp) ? tierComp.Tier : 1;
        ApplyTier(ent.Owner, tier, updateProvider: tier > 1);
        // Recalled ships load with mapInit: true, so GunComponent never gets its MapInitEvent.
        // Uninitialized maps (prototype save sweep) must not mutate component data at startup.
        if (_map.IsInitialized(Transform(ent.Owner).MapID) && TryComp<GunComponent>(ent.Owner, out var gun))
            _gun.RefreshModifiers((ent.Owner, gun));
        EnsureFullAmmo(ent.Owner);
        _turretLoad.RecalculateForEntity(ent.Owner);
    }

    /// <summary>Every turret spawns and recalls fully loaded, regardless of saved counts.</summary>
    private void EnsureFullAmmo(EntityUid uid)
    {
        // Startup on uninitialized maps (e.g. the prototype save sweep) must not mutate saved
        // component data; prototype defaults are already full. Recalled ships load onto an
        // initialized map, so they still refill here.
        if (!_map.IsInitialized(Transform(uid).MapID))
            return;

        if (TryComp<BasicEntityAmmoProviderComponent>(uid, out var basic) &&
            basic.Capacity is { } capacity && (basic.Count ?? 0) < capacity)
            _gun.UpdateBasicEntityAmmoCount((uid, basic), capacity);

        if (TryComp<BatteryComponent>(uid, out var battery) && !_battery.IsFull((uid, battery)))
            _battery.SetCharge((uid, battery), battery.MaxCharge);

        if (TryComp<MaterialAmmoProviderComponent>(uid, out var material) &&
            TryComp<MaterialStorageComponent>(uid, out var storage))
        {
            var limit = storage.StorageLimit ?? int.MaxValue;
            var current = _materialStorage.GetMaterialAmount(uid, material.Material, storage);
            if (current < limit)
                _materialStorage.TryChangeMaterialAmount(uid, material.Material, limit - current, storage);
        }

        if (TryComp<MagazineAmmoProviderComponent>(uid, out _))
            EnsureFullMagazine(uid);
    }

    private void EnsureFullMagazine(EntityUid uid)
    {
        if (_gun.GetMagazineEntity(uid) is not { } magazine)
        {
            if (!_slots.TryGetSlot(uid, SharedGunSystem.MagazineSlot, out var slot) || slot.HasItem)
                return;

            InsertFullGrenadeMagazine(uid);
            return;
        }

        if (!TryComp<BallisticAmmoProviderComponent>(magazine, out var ballistic))
            return;

        // An empty cartridge has no projectile prototype, so it cannot refill itself.
        if (ballistic.Proto is null)
        {
            if (!_slots.TryEject(uid, SharedGunSystem.MagazineSlot, null, out var ejected, doAfter: false) ||
                ejected is not { } old)
                return;

            QueueDel(old);
            InsertFullGrenadeMagazine(uid);
            return;
        }

        if (ballistic.Count < ballistic.Capacity)
            _gun.RefillBallisticAmmo((magazine, ballistic));
    }

    private void InsertFullGrenadeMagazine(EntityUid uid)
    {
        var spawned = Spawn(DefaultGrenadeMagazine, Transform(uid).Coordinates);
        if (!_slots.TryInsert(uid, SharedGunSystem.MagazineSlot, spawned, null))
        {
            QueueDel(spawned);
            return;
        }

        if (TryComp<BallisticAmmoProviderComponent>(spawned, out var spawnedBallistic))
            _gun.RefillBallisticAmmo((spawned, spawnedBallistic));
    }

    // Grenade tiers scale the fired ordinary grenade, while other families pick a tier projectile proto.
    private void OnTurretShot(Entity<GunComponent> ent, ref AmmoShotEvent args)
    {
        if (!HasComp<ShuttleTurretComponent>(ent.Owner))
            return;

        if (!TryGetFamily(ent.Owner, out var family) || family.Turret != GrenadeTurret)
            return;

        var tier = TryComp<ShuttleTurretTierComponent>(ent, out var tierComp) ? tierComp.Tier : 1;
        var scale = tier <= 1 ? 1f : tier >= 3 ? Mk3Scale : Mk2Scale;
        foreach (var projectile in args.FiredProjectiles)
        {
            if (TerminatingOrDeleted(projectile) || !Exists(projectile))
                continue;

            // Ordinary grenades are not ship weapon projectiles by themselves; mark the fired shell
            // so it behaves like other turret rounds and is not reflected by shuttle hull plating.
            EnsureComp<ShipWeaponProjectileComponent>(projectile);

            if (scale == 1f)
                continue;

            if (TryComp<ProjectileComponent>(projectile, out var proj) && !proj.Damage.Empty)
            {
                proj.Damage *= scale;
                Dirty(projectile, proj);
            }

            _explosion.ScaleExplosive(projectile, scale);

            if (TryComp<StaminaDamageOnCollideComponent>(projectile, out var stamina))
            {
                stamina.Damage *= scale;
                stamina.Overtime *= scale;
                Dirty(projectile, stamina);
            }
        }
    }

    /// <summary>Sets a single turret tier and applies the matching visuals and ammo provider.</summary>
    public void SetTurretTier(EntityUid uid, int tier)
    {
        tier = Math.Clamp(tier, 1, ShuttleTurretTiers.MaxTier);
        var comp = EnsureComp<ShuttleTurretTierComponent>(uid);
        comp.Tier = tier;
        Dirty(uid, comp);
        ApplyTier(uid, tier, updateProvider: true);
    }

    /// <summary>
    ///     Upgrades every anchored turret on the grid that is below the target tier.
    ///     Returns how many turrets changed.
    /// </summary>
    public int UpgradeGrid(EntityUid grid, int targetTier)
    {
        targetTier = Math.Clamp(targetTier, 2, ShuttleTurretTiers.MaxTier);
        var upgraded = 0;
        var query = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!xform.Anchored || xform.GridUid != grid)
                continue;

            var current = TryComp<ShuttleTurretTierComponent>(uid, out var comp) ? comp.Tier : 1;
            if (current >= targetTier)
                continue;

            SetTurretTier(uid, targetTier);
            upgraded++;
        }

        return upgraded;
    }

    private void ApplyTier(EntityUid uid, int tier, bool updateProvider)
    {
        tier = Math.Clamp(tier, 1, ShuttleTurretTiers.MaxTier);
        _appearance.SetData(uid, ShuttleTurretTierVisuals.Tier, tier);
        if (!updateProvider || tier <= 1 || !TryGetFamily(uid, out var family))
            return;

        var projectile = tier >= 3 ? family.Mk3Projectile : family.Mk2Projectile;
        if (projectile is null)
            return;

        if (TryComp<BasicEntityAmmoProviderComponent>(uid, out var basic))
            basic.Proto = projectile;
        if (TryComp<BatteryAmmoProviderComponent>(uid, out var battery))
            battery.Prototype = projectile;
        if (TryComp<MaterialAmmoProviderComponent>(uid, out var material))
            material.Proto = projectile;
    }

    private bool TryGetFamily(EntityUid uid, out ShuttleTurretFamily family)
    {
        if (ShuttleTurretTiers.TryGetFamily(MetaData(uid).EntityPrototype?.ID, out family))
            return true;

        if (TryComp<BasicEntityAmmoProviderComponent>(uid, out var basic) &&
            ShuttleTurretTiers.TryGetFamilyByProjectile(basic.Proto, out family))
            return true;
        if (TryComp<BatteryAmmoProviderComponent>(uid, out var battery) &&
            ShuttleTurretTiers.TryGetFamilyByProjectile(battery.Prototype, out family))
            return true;
        if (TryComp<MaterialAmmoProviderComponent>(uid, out var material) &&
            ShuttleTurretTiers.TryGetFamilyByProjectile(material.Proto, out family))
            return true;

        family = default;
        return false;
    }
}
