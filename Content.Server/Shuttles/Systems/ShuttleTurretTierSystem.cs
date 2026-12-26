// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Explosion.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Prototypes;

namespace Content.Server.Shuttles.Systems;

/// <summary>Shared armament tier rules for the shipyard and the runtime turret tier system.</summary>
public static class ShuttleTurretTiers
{
    public const int MaxTier = 3;
    public const int Mk2Credits = 10_000;
    public const int Mk3Credits = 20_000;

    // Armament tiers keep the base projectile type and scale its damage and explosion instead.
    public const float Mk2DamageMultiplier = 1.25f;
    public const float Mk3DamageMultiplier = 1.5f;

    private static readonly string[] TurretPrototypes =
    {
        "MiniShuttleMachineGun",
        "MiniShuttleLaser",
        "MiniShuttleIon",
        "MiniShuttleGrenade",
        "MiniShuttleAutocannon",
        "MiniShuttleRailgun",
        "MiniShuttlePlasma",
        "MiniShuttleRocket",
    };

    private static readonly string[] BaseProjectiles =
    {
        "BulletShuttleMachineGun",
        "BulletShuttleLaser",
        "BulletShuttleIon",
        "BulletGrenadeShuttleLauncher",
        "BulletShuttleAutocannon",
        "BulletShuttleRailgun",
        "BulletShuttlePlasma",
        "BulletGrenadeShuttleRocket",
    };

    public static bool IsTurretPrototype(string? prototypeId)
    {
        foreach (var turret in TurretPrototypes)
        {
            if (turret == prototypeId)
                return true;
        }

        return false;
    }

    public static float DamageMultiplier(int tier) => tier switch
    {
        >= 3 => Mk3DamageMultiplier,
        2 => Mk2DamageMultiplier,
        _ => 1f,
    };

    /// <summary>Strips the old per-tier Mk2/Mk3 projectile suffix from saved turrets.</summary>
    public static bool TryGetBaseProjectile(EntProtoId? projectile, out EntProtoId baseProjectile)
    {
        var id = projectile?.Id;
        if (id != null &&
            (id.EndsWith("Mk2", StringComparison.Ordinal) || id.EndsWith("Mk3", StringComparison.Ordinal)))
        {
            var baseId = id[..^3];
            if (Array.IndexOf(BaseProjectiles, baseId) >= 0)
            {
                baseProjectile = baseId;
                return true;
            }
        }

        baseProjectile = default;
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

/// <summary>Applies turret armament tiers to visuals and scales the shared projectile on fire.</summary>
public sealed class ShuttleTurretTierSystem : EntitySystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ShuttleTurretComponent, ComponentStartup>(OnTurretStartup);
        SubscribeLocalEvent<ShuttleTurretTierComponent, AmmoShotEvent>(OnTurretAmmoShot);
    }

    // ComponentStartup also runs for ships loaded with mapInit: true, unlike MapInitEvent.
    private void OnTurretStartup(Entity<ShuttleTurretComponent> ent, ref ComponentStartup args)
    {
        var tier = TryComp<ShuttleTurretTierComponent>(ent, out var tierComp) ? tierComp.Tier : 1;
        NormalizeProjectile(ent.Owner);
        ApplyTier(ent.Owner, tier);
    }

    /// <summary>Sets a single turret tier and applies the matching visuals.</summary>
    public void SetTurretTier(EntityUid uid, int tier)
    {
        tier = Math.Clamp(tier, 1, ShuttleTurretTiers.MaxTier);
        var comp = EnsureComp<ShuttleTurretTierComponent>(uid);
        comp.Tier = tier;
        Dirty(uid, comp);
        NormalizeProjectile(uid);
        ApplyTier(uid, tier);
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

    private void ApplyTier(EntityUid uid, int tier)
    {
        tier = Math.Clamp(tier, 1, ShuttleTurretTiers.MaxTier);
        _appearance.SetData(uid, ShuttleTurretTierVisuals.Tier, tier);
    }

    private void NormalizeProjectile(EntityUid uid)
    {
        if (TryComp<BasicEntityAmmoProviderComponent>(uid, out var basic) &&
            ShuttleTurretTiers.TryGetBaseProjectile(basic.Proto, out var baseProjectile))
            basic.Proto = baseProjectile;

        if (TryComp<BatteryAmmoProviderComponent>(uid, out var battery) &&
            ShuttleTurretTiers.TryGetBaseProjectile(battery.Prototype, out baseProjectile))
            battery.Prototype = baseProjectile;

        if (TryComp<MaterialAmmoProviderComponent>(uid, out var material) &&
            ShuttleTurretTiers.TryGetBaseProjectile(material.Proto, out baseProjectile))
            material.Proto = baseProjectile;
    }

    private void OnTurretAmmoShot(Entity<ShuttleTurretTierComponent> ent, ref AmmoShotEvent args)
    {
        var multiplier = ShuttleTurretTiers.DamageMultiplier(ent.Comp.Tier);
        if (multiplier == 1f)
            return;

        foreach (var projectile in args.FiredProjectiles)
        {
            if (TryComp<ProjectileComponent>(projectile, out var projectileComp))
                projectileComp.Damage = projectileComp.Damage * multiplier;

            _explosion.ScaleExplosionIntensity(projectile, multiplier);
        }
    }
}
