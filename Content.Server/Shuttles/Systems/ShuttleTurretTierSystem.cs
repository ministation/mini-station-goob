// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Shuttles.Systems;

/// <summary>Base turret prototype and tier projectile prototypes for one turret family.</summary>
public readonly record struct ShuttleTurretFamily(string Turret, string BaseProjectile, string Mk2Projectile, string Mk3Projectile);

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
        new("MiniShuttleGrenade", "BulletGrenadeShuttleLauncher", "BulletGrenadeShuttleLauncherMk2", "BulletGrenadeShuttleLauncherMk3"),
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
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, ComponentStartup>(OnTurretStartup);
    }

    // ComponentStartup also runs for recalled ships saved with mapInit: true, unlike MapInitEvent.
    private void OnTurretStartup(Entity<ShuttleTurretComponent> ent, ref ComponentStartup args)
    {
        var tier = TryComp<ShuttleTurretTierComponent>(ent, out var tierComp) ? tierComp.Tier : 1;
        ApplyTier(ent.Owner, tier, updateProvider: tier > 1);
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
