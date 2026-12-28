// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mono.SpaceArtillery;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Mining;
using Content.Server.Shuttles.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Implements the circular station deflector: blocks high-speed shuttles, meteors, projectiles and hitscan rays,
/// drains energy from station SMES and broadcasts the impact arc to clients.
/// </summary>
public sealed class SectorDeflectorSystem : EntitySystem
{
    private const float BulletArcLength = 10f;
    private const float MeteorArcScale = 0.4f;
    private const float GrenadeArcScale = 0.25f;
    private const float ShuttleArcScale = 1.8f;
    private const float BounceRestitution = 0.55f;
    private const float GrenadeBounceFactor = 0.75f;
    private const float MinBounceSpeed = 2f;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WindowTag = "Window";
    private static readonly ProtoId<TagPrototype> AirlockTag = "Airlock";

    [Dependency] private readonly SectorDeflectorPowerSystem _power = default!;
    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private readonly Dictionary<EntityUid, (MapId Map, Vector2 Position)> _projectilePrev = new();
    private readonly Dictionary<(EntityUid Shuttle, EntityUid Shield), float> _shuttleEdge = new();
    private readonly Dictionary<EntityUid, TrackedProjectile> _trackedProjectiles = new();
    private readonly Dictionary<EntityUid, (MapId Map, Vector2 Center, float Radius)> _shuttleLast = new();
    private readonly Dictionary<EntityUid, (MapId Map, Vector2 Center, float Radius)> _shieldLast = new();
    private readonly HashSet<EntityUid> _sealedGrids = new();
    private readonly List<ShieldInfo> _shields = new();

    private readonly record struct ShieldInfo(
        EntityUid Grid,
        SectorDeflectorComponent Comp,
        TransformComponent Xform,
        PhysicsComponent? Body,
        Vector2 WorldCenter,
        bool Changed = false);

    private readonly record struct TrackedProjectile(
        ProjectileComponent Projectile,
        TransformComponent Xform,
        PhysicsComponent Body,
        MetaDataComponent Meta,
        bool IsMeteor,
        bool IsShipProjectile,
        bool HasGrenadeId);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SectorDeflectorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnBeforeSolve);
        SubscribeLocalEvent<HitscanBasicRaycastComponent, AttemptHitscanRaycastFiredEvent>(OnHitscanAttempt);
        SubscribeLocalEvent<ProjectileComponent, ComponentStartup>(OnProjectileStartup);
        SubscribeLocalEvent<ProjectileComponent, ComponentShutdown>(OnProjectileShutdown);
        SubscribeLocalEvent<MeteorComponent, ComponentStartup>(OnMeteorStartup);
        SubscribeLocalEvent<ShipWeaponProjectileComponent, ComponentStartup>(OnShipProjectileStartup);
        // TransformComponent is present on every damageable entity and its event pair is free;
        // DamageableComponent already has a directed handler for this event in Goobstation.
        SubscribeLocalEvent<TransformComponent, BeforeDamageChangedEvent>(OnBeforeDamageChanged);
    }

    private void OnStartup(EntityUid uid, SectorDeflectorComponent component, ComponentStartup args)
    {
        RefreshBounds(uid, component);
        // Stations, outposts and shuttles spawn with a shield, so they should not start in vacuum.
        _atmosphere.EnsureBreathableAtmosphere(uid);
    }

    private void OnProjectileStartup(EntityUid uid, ProjectileComponent projectile, ComponentStartup args)
    {
        TryTrackProjectile(uid, projectile);
    }

    private void OnMeteorStartup(EntityUid uid, MeteorComponent component, ComponentStartup args)
    {
        if (TryComp<ProjectileComponent>(uid, out var projectile))
            TryTrackProjectile(uid, projectile);
    }

    private void OnShipProjectileStartup(EntityUid uid, ShipWeaponProjectileComponent component, ComponentStartup args)
    {
        if (TryComp<ProjectileComponent>(uid, out var projectile))
            TryTrackProjectile(uid, projectile);
    }

    private void OnProjectileShutdown(EntityUid uid, ProjectileComponent projectile, ComponentShutdown args)
    {
        _trackedProjectiles.Remove(uid);
        _projectilePrev.Remove(uid);
    }

    private void TryTrackProjectile(EntityUid uid, ProjectileComponent projectile)
    {
        var isMeteor = HasComp<MeteorComponent>(uid);
        var isShipProjectile = HasComp<ShipWeaponProjectileComponent>(uid);
        var hasGrenadeId = IsGrenadeProjectile(uid);
        if (!isMeteor && !isShipProjectile && !hasGrenadeId)
            return;

        if (!TryComp<TransformComponent>(uid, out var xform) ||
            !TryComp<PhysicsComponent>(uid, out var body) ||
            !TryComp<MetaDataComponent>(uid, out var meta))
        {
            return;
        }

        _trackedProjectiles[uid] = new TrackedProjectile(projectile, xform, body, meta, isMeteor, isShipProjectile, hasGrenadeId);
    }

    public void RefreshBounds(EntityUid grid, SectorDeflectorComponent shield)
    {
        if (!TryComp<MapGridComponent>(grid, out var mapGrid) || !TryComp<TransformComponent>(grid, out _))
            return;

        var box = mapGrid.LocalAABB;
        shield.Center = box.Center;
        var hullRadius = new Vector2(box.Width, box.Height).Length() * 0.5f;
        shield.Radius = shield.ShuttleTier > 0
            ? hullRadius + 0.5f
            : MathF.Max(4f, hullRadius + SectorDeflectorComponent.ShieldMargin);
    }

    private TimeSpan _nextFieldUpdate;

    private void OnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent ev)
    {
        if (ev.Prediction)
            return;

        var shields = CollectShields(_shields, trackChanges: true);
        SyncShieldAtmosphere(shields);
        if (shields.Count == 0)
        {
            _projectilePrev.Clear();
            _shuttleEdge.Clear();
            _shuttleLast.Clear();
            _shieldLast.Clear();
            return;
        }

        if (_timing.CurTime >= _nextFieldUpdate)
        {
            _nextFieldUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.5);
            foreach (var info in shields)
            {
                var shield = info.Comp;
                if (!shield.IsActive || shield.Radius <= 0f)
                    continue;

                var field = new SectorDeflectorHitEvent(GetNetEntity(info.Grid), shield.Center,
                    shield.Radius, 0f, shield.Typan, shield.Outpost, 1f, info.Xform.MapID, info.WorldCenter,
                    pirate: shield.Pirate);
                RaiseNetworkEvent(new SectorDeflectorFieldEvent(field), GetShieldEventFilter(info.Xform.MapID, shield.Pirate));
            }
        }

        ProcessProjectiles(shields);
        ProcessShuttles(shields);
    }

    private void SyncShieldAtmosphere(List<ShieldInfo> shields)
    {
        foreach (var info in shields)
        {
            var active = info.Comp.IsActive;
            if (!_atmosphere.SetGridSpaceSealed(info.Grid, active))
            {
                _sealedGrids.Remove(info.Grid);
                continue;
            }

            if (active)
                _sealedGrids.Add(info.Grid);
            else
                _sealedGrids.Remove(info.Grid);
        }

        if (_sealedGrids.Count == 0)
            return;

        List<EntityUid>? stale = null;
        foreach (var grid in _sealedGrids)
        {
            if (TryComp<SectorDeflectorComponent>(grid, out var shield) && shield.IsActive)
                continue;

            stale ??= new List<EntityUid>();
            stale.Add(grid);
        }

        if (stale == null)
            return;

        foreach (var grid in stale)
        {
            _atmosphere.SetGridSpaceSealed(grid, false);
            _sealedGrids.Remove(grid);
        }
    }

    private List<ShieldInfo> CollectShields(List<ShieldInfo>? target = null, bool trackChanges = false)
    {
        var shields = target ?? new List<ShieldInfo>();
        shields.Clear();
        var query = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (query.MoveNext(out var grid, out var shield, out var xform))
        {
            if (xform.MapID == MapId.Nullspace)
                continue;

            if (shield.ShuttleTier > 0 || shield.Radius <= 0f)
                RefreshBounds(grid, shield);

            var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(xform));
            TryComp<PhysicsComponent>(grid, out var body);
            var changed = false;
            if (trackChanges)
            {
                var state = (xform.MapID, center, shield.Radius);
                changed = !_shieldLast.TryGetValue(grid, out var last) || last != state;
                if (changed)
                    _shieldLast[grid] = state;
            }
            shields.Add(new ShieldInfo(grid, shield, xform, body, center, changed));
        }

        return shields;
    }

    private void ProcessProjectiles(List<ShieldInfo> shields)
    {
        // Only tracked projectiles can interact with the shield; ordinary bullets are skipped by
        // construction instead of being scanned and rejected every physics step.
        foreach (var (uid, tracked) in _trackedProjectiles)
        {
            var xform = tracked.Xform;
            if (TerminatingOrDeleted(uid, tracked.Meta) || tracked.Body.Deleted || xform.MapID == MapId.Nullspace || Paused(uid, tracked.Meta))
                continue;

            // Ordinary bullets pass through the shield without any reaction.
            var isMeteor = tracked.IsMeteor;
            var isShipProjectile = tracked.IsShipProjectile;
            var hasGrenadeId = tracked.HasGrenadeId;
            var isGrenade = !isShipProjectile && hasGrenadeId;
            if (!isMeteor && !isGrenade && !isShipProjectile)
                continue;

            var position = _transform.GetWorldPosition(xform);
            var hadPrevious = _projectilePrev.TryGetValue(uid, out var previous) && previous.Map == xform.MapID;
            var intercepted = false;

            foreach (var info in shields)
            {
                if (info.Xform.MapID != xform.MapID)
                    continue;

                var hit = position;
                var crossing = hadPrevious && TrySegmentCircle(previous.Position, position, info.WorldCenter, info.Comp.Radius, out hit);
                // Meteors are external hazards even when they first appear inside the field
                // (spawned inside, or the shuttle flew into them). Grenades still only bounce on entry.
                var alreadyInside = !crossing && !hadPrevious && isMeteor &&
                    Vector2.DistanceSquared(position, info.WorldCenter) <= info.Comp.Radius * info.Comp.Radius;
                if (!crossing && !alreadyInside)
                    continue;

                var hpDamage = isMeteor
                    ? SectorDeflectorComponent.ShuttleMeteorHp
                    : isGrenade
                        ? SectorDeflectorComponent.ShuttleGrenadeHp
                        : MathF.Max(GetDamageTotal(tracked.Projectile.Damage), hasGrenadeId ? SectorDeflectorComponent.ShuttleGrenadeHp : 1f);

                if (!_power.TryIntercept(info.Grid, info.Comp, hpDamage))
                    continue;

                if (isMeteor)
                {
                    QueueDel(uid);
                    // Keep tracking until the deletion is processed, otherwise alreadyInside repeats each physics step.
                    _projectilePrev[uid] = (xform.MapID, _transform.GetWorldPosition(uid));
                }
                else
                {
                    ReflectProjectile(uid, tracked.Body, info, previous.Position, position, hit);
                    _projectilePrev[uid] = (xform.MapID, _transform.GetWorldPosition(uid));
                }
                Intercept(info, hit, isMeteor ? MeteorArcScale : isGrenade ? GrenadeArcScale : GetBulletArcScale(info.Comp.Radius));
                intercepted = true;
                break;
            }

            if (!intercepted)
                _projectilePrev[uid] = (xform.MapID, position);
        }
    }

    private void ProcessShuttles(List<ShieldInfo> shields)
    {
        var shuttles = EntityQueryEnumerator<ShuttleComponent, MapGridComponent, TransformComponent, PhysicsComponent>();
        while (shuttles.MoveNext(out var shuttle, out _, out var mapGrid, out var xform, out var body))
        {
            if (TerminatingOrDeleted(shuttle) || xform.MapID == MapId.Nullspace || HasComp<FTLComponent>(shuttle))
                continue;

            // The shielded station itself and its home grids never count as attackers.
            if ((TryComp<SectorDeflectorComponent>(shuttle, out var ownShield) && ownShield.ShuttleTier == 0) ||
                (TryComp<SectorStationSideComponent>(shuttle, out var side) && side.HideOnRadar))
                continue;

            // Only a shuttle that crosses the field from the outside is bounced, and only at the field border.
            // A shuttle that is already inside (docked, slow entry, FTL arrival) is not touched by the shield.
            var center = Vector2.Transform(mapGrid.LocalAABB.Center, _transform.GetWorldMatrix(xform));
            var shipRadius = new Vector2(mapGrid.LocalAABB.Width, mapGrid.LocalAABB.Height).Length() * 0.5f;
            var state = (xform.MapID, center, shipRadius);
            var moved = !_shuttleLast.TryGetValue(shuttle, out var last) || last != state;
            if (moved)
                _shuttleLast[shuttle] = state;

            foreach (var info in shields)
            {
                // An unchanged shuttle against an unchanged shield has the same edge as last tick,
                // so it cannot cross the boundary and the stored edge needs no update.
                if (!moved && !info.Changed)
                    continue;

                if (info.Grid == shuttle || info.Xform.MapID != xform.MapID)
                    continue;

                var delta = center - info.WorldCenter;
                var dist = delta.Length();
                var edge = dist - shipRadius;
                var key = (shuttle, info.Grid);

                if (!_shuttleEdge.TryGetValue(key, out var previousEdge))
                {
                    _shuttleEdge[key] = edge;
                    continue;
                }

                if (previousEdge > info.Comp.Radius && edge <= info.Comp.Radius)
                {
                    var relativeVelocity = body.LinearVelocity - (info.Body?.LinearVelocity ?? Vector2.Zero);
                    var movingInward = Vector2.Dot(relativeVelocity, delta) < 0f;
                    if (movingInward &&
                        relativeVelocity.LengthSquared() >= SectorDeflectorComponent.ActivationSpeed * SectorDeflectorComponent.ActivationSpeed &&
                        _power.TryIntercept(info.Grid, info.Comp, SectorDeflectorComponent.ShuttleCollisionMinHp))
                    {
                        if (BounceShuttle(shuttle, info, ShuttleArcScale, reposition: true))
                        {
                            _shuttleEdge.Remove(key);
                            break;
                        }
                    }
                }

                _shuttleEdge[key] = edge;
            }
        }

        // Shuttle and shield components cannot subscribe to ComponentShutdown: ShuttleSystem already owns
        // the ShuttleComponent shutdown event. Drop stale tracking entries lazily instead.
        if (_shuttleLast.Count > 128 || _shuttleEdge.Count > 128 || _shieldLast.Count > 32)
            PruneStaleTracking();
    }

    private void PruneStaleTracking()
    {
        if (_shuttleLast.Count > 128)
        {
            var stale = new List<EntityUid>();
            foreach (var uid in _shuttleLast.Keys)
            {
                if (!Exists(uid))
                    stale.Add(uid);
            }
            foreach (var uid in stale)
                _shuttleLast.Remove(uid);
        }

        if (_shuttleEdge.Count > 128)
        {
            var stale = new List<(EntityUid Shuttle, EntityUid Shield)>();
            foreach (var (shuttle, shield) in _shuttleEdge.Keys)
            {
                if (!Exists(shuttle) || !Exists(shield))
                    stale.Add((shuttle, shield));
            }
            foreach (var key in stale)
                _shuttleEdge.Remove(key);
        }

        if (_shieldLast.Count > 32)
        {
            var stale = new List<EntityUid>();
            foreach (var uid in _shieldLast.Keys)
            {
                if (!Exists(uid))
                    stale.Add(uid);
            }
            foreach (var uid in stale)
                _shieldLast.Remove(uid);
        }
    }

    private void OnHitscanAttempt(Entity<HitscanBasicRaycastComponent> ent, ref AttemptHitscanRaycastFiredEvent args)
    {
        if (args.Cancelled || args.Data.HitEntity is not { } target)
            return;

        var originEntity = args.Data.Gun;
        TransformComponent? gunXform = null;
        if (!TryComp(originEntity, out gunXform) && args.Data.Shooter is { } shooter)
            TryComp(shooter, out gunXform);
        if (gunXform == null)
            return;

        var mapId = gunXform.MapID;
        if (mapId == MapId.Nullspace || !TryComp<TransformComponent>(target, out var targetXform) || targetXform.MapID != mapId)
            return;

        var direction = args.Data.ShotDirection;
        if (direction.LengthSquared() < 1e-6f)
            return;
        direction = direction.Normalized();

        var origin = _transform.GetWorldPosition(gunXform);
        var targetPosition = _transform.GetWorldPosition(targetXform);

        foreach (var info in CollectShields())
        {
            if (info.Xform.MapID != mapId)
                continue;

            var radiusSq = info.Comp.Radius * info.Comp.Radius;
            if (Vector2.DistanceSquared(origin, info.WorldCenter) <= radiusSq)
                continue;

            if (targetXform.GridUid != info.Grid && Vector2.DistanceSquared(targetPosition, info.WorldCenter) > radiusSq)
                continue;

            if (!TryRayCircle(origin, direction, info.WorldCenter, info.Comp.Radius, out var hit))
                continue;

            if (!_power.TryIntercept(info.Grid, info.Comp, SectorDeflectorComponent.ShuttleHitscanHp))
                continue;

            args.Cancelled = true;
            Intercept(info, hit, GetBulletArcScale(info.Comp.Radius));
            return;
        }
    }

    private void OnBeforeDamageChanged(EntityUid uid, TransformComponent xform, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive())
            return;

        // The shield protects the hull, not meteor or projectile entities themselves.
        if (HasComp<MeteorComponent>(uid) || HasComp<ProjectileComponent>(uid))
            return;

        if (xform.GridUid is not { } grid ||
            !TryComp<SectorDeflectorComponent>(grid, out var shield))
            return;

        var damage = 0f;
        foreach (var value in args.Damage.DamageDict.Values)
        {
            if (value > 0)
                damage += value.Float();
        }

        if (damage <= 0f)
            return;

        if (shield.ShuttleTier > 0)
        {
            // Damage dealt by someone standing on the same grid is internal and passes through.
            if (args.Origin is { } origin && origin != uid &&
                !HasComp<MeteorComponent>(origin) && !HasComp<ProjectileComponent>(origin) &&
                TryComp<TransformComponent>(origin, out var originXform) && originXform.GridUid == grid)
                return;

            if (!_power.TryIntercept(grid, shield, damage))
                return;
        }
        else
        {
            // Station shields keep the outer hull sealed even when the attacker is already inside the field.
            if (!IsHullStructure(uid) || !_power.TryIntercept(grid, shield, damage))
                return;
        }

        args.Cancelled = true;
        var gridXform = Transform(grid);
        var info = new ShieldInfo(grid, shield, gridXform, null,
            Vector2.Transform(shield.Center, _transform.GetWorldMatrix(gridXform)));
        Intercept(info, _transform.GetWorldPosition(xform), GrenadeArcScale);
    }

    public bool TryAbsorbImpact(EntityUid grid, float energy, Vector2 worldPoint)
    {
        if (!_power.TryAbsorbImpact(grid, energy))
            return false;

        var shield = Comp<SectorDeflectorComponent>(grid);
        var xform = Transform(grid);
        var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(xform));
        // Hull contact gets the visual hit effect, but it is not a deflected threat.
        Intercept(new ShieldInfo(grid, shield, xform, null, center), worldPoint, ShuttleArcScale, shuttle: true, countHit: false);
        return true;
    }

    private bool IsHullStructure(EntityUid uid)
    {
        if (_tags.HasAnyTag(uid, WallTag, WindowTag, AirlockTag))
            return true;

        // Doors, shutters, firelocks, windoors and similar airtight barriers keep the hull sealed.
        return HasComp<AirtightComponent>(uid) &&
               (HasComp<OccluderComponent>(uid) || HasComp<DoorComponent>(uid));
    }

    private bool BounceShuttle(EntityUid shuttle, in ShieldInfo info, float arcScale, bool reposition)
    {
        if (!TryComp<MapGridComponent>(shuttle, out var mapGrid) ||
            !TryComp<TransformComponent>(shuttle, out var xform) ||
            !TryComp<PhysicsComponent>(shuttle, out var body))
            return false;

        var shipCenter = Vector2.Transform(mapGrid.LocalAABB.Center, _transform.GetWorldMatrix(xform));
        var shipRadius = new Vector2(mapGrid.LocalAABB.Width, mapGrid.LocalAABB.Height).Length() * 0.5f;
        var delta = shipCenter - info.WorldCenter;
        var dist = delta.Length();
        var direction = dist > 0.001f ? delta / dist : Vector2.UnitX;
        var stationVelocity = info.Body?.LinearVelocity ?? Vector2.Zero;
        var relativeVelocity = body.LinearVelocity - stationVelocity;
        var radialVelocity = Vector2.Dot(relativeVelocity, direction);
        if (radialVelocity < 0f)
            relativeVelocity -= 2f * radialVelocity * direction;
        relativeVelocity *= BounceRestitution;
        radialVelocity = Vector2.Dot(relativeVelocity, direction);
        if (radialVelocity < MinBounceSpeed)
            relativeVelocity += direction * (MinBounceSpeed - radialVelocity);

        if (reposition)
        {
            var targetCenter = info.WorldCenter + direction * (info.Comp.Radius + shipRadius + 0.5f);
            _transform.SetWorldPosition(shuttle, _transform.GetWorldPosition(shuttle) + targetCenter - shipCenter);
        }

        _physics.SetLinearVelocity(shuttle, stationVelocity + relativeVelocity, body: body);
        _physics.SetAngularVelocity(shuttle, 0f, body: body);
        var impact = info.WorldCenter + direction * info.Comp.Radius;
        Intercept(info, impact, arcScale, shuttle: true);
        return true;
    }

    private static float GetBulletArcScale(float radius)
    {
        var fullArcAngle = 2f * SectorDeflectorHitEvent.BaseTotalHalfAngle;
        return Math.Clamp(BulletArcLength / (fullArcAngle * MathF.Max(1f, radius)), 0.01f, 0.5f);
    }

    private bool IsGrenadeProjectile(EntityUid projectile)
    {
        return MetaData(projectile).EntityPrototype?.ID is { } id && id.StartsWith("BulletGrenade", StringComparison.Ordinal);
    }

    private static float GetDamageTotal(DamageSpecifier? damage)
    {
        if (damage == null)
            return 0f;

        var total = 0f;
        foreach (var value in damage.DamageDict.Values)
        {
            if (value > 0)
                total += value.Float();
        }

        return total;
    }

    private void ReflectProjectile(EntityUid projectile, PhysicsComponent body, in ShieldInfo info,
        Vector2 previousPosition, Vector2 position, Vector2 hit)
    {
        var normal = hit - info.WorldCenter;
        normal = normal.LengthSquared() > 0.001f ? normal.Normalized() : Vector2.UnitX;
        var velocity = body.LinearVelocity;
        if (velocity.LengthSquared() < 0.01f)
            velocity = position - previousPosition;
        var reflected = velocity - 2f * Vector2.Dot(velocity, normal) * normal;
        reflected *= GrenadeBounceFactor;
        if (Vector2.Dot(reflected, normal) <= 0f)
            reflected = normal * MathF.Max(velocity.Length() * GrenadeBounceFactor, 4f);
        var bouncePosition = info.WorldCenter + normal * (info.Comp.Radius + 0.5f);
        _transform.SetWorldPosition(projectile, bouncePosition);
        _physics.SetLinearVelocity(projectile, reflected, body: body);
        _physics.SetAngularVelocity(projectile, 0f, body: body);

        // The bounced shell belongs to the shield now: it must not hit the hull it bounced off.
        if (TryComp<ShipWeaponProjectileComponent>(projectile, out var shell))
        {
            shell.LaunchGrid = GetNetEntity(info.Grid);
            Dirty(projectile, shell);
        }

        // Credit the bounce to the shield so it counts as external damage if it returns to the attacker.
        if (TryComp<ProjectileComponent>(projectile, out var proj))
        {
            proj.Shooter = info.Grid;
            proj.Weapon = info.Grid;
            Dirty(projectile, proj);
        }
    }

    private void Intercept(ShieldInfo info, Vector2 worldPoint, float arcScale, bool shuttle = false, bool countHit = true)
    {
        if (countHit)
            info.Comp.Hits++;
        info.Comp.LastHit = _timing.CurTime;
        var local = Vector2.Transform(worldPoint, _transform.GetInvWorldMatrix(info.Xform));
        var angle = MathF.Atan2(local.Y - info.Comp.Center.Y, local.X - info.Comp.Center.X);
        var ev = new SectorDeflectorHitEvent(GetNetEntity(info.Grid), info.Comp.Center, info.Comp.Radius, angle, info.Comp.Typan, info.Comp.Outpost,
            arcScale, info.Xform.MapID, info.WorldCenter,
            MathF.Atan2(worldPoint.Y - info.WorldCenter.Y, worldPoint.X - info.WorldCenter.X), shuttle, pirate: info.Comp.Pirate,
            broken: info.Comp.Broken);
        RaiseNetworkEvent(ev, GetShieldEventFilter(info.Xform.MapID, info.Comp.Pirate));
    }

    /// <summary>
    /// Pirate shield events carry the hidden outpost coordinates, so only pirates may receive them.
    /// </summary>
    private Filter GetShieldEventFilter(MapId mapId, bool pirate)
    {
        var filter = Filter.BroadcastMap(mapId);
        if (!pirate)
            return filter;

        var sector = EntityManager.System<SectorExpeditionSystem>();
        return filter.RemoveWhereAttachedEntity(actor => !sector.IsPirate(actor));
    }

    private static bool TrySegmentCircle(Vector2 start, Vector2 end, Vector2 center, float radius, out Vector2 hit)
    {
        hit = default;
        var delta = end - start;
        var offset = start - center;
        var a = Vector2.Dot(delta, delta);
        if (a < 1e-8f)
            return false;

        // Only rays entering from outside are blocked; shots fired inside pass freely.
        if (Vector2.Dot(offset, offset) <= radius * radius)
            return false;

        var b = 2f * Vector2.Dot(offset, delta);
        var c = Vector2.Dot(offset, offset) - radius * radius;
        var discriminant = b * b - 4f * a * c;
        if (discriminant < 0f)
            return false;

        var t = (-b - MathF.Sqrt(discriminant)) / (2f * a);
        if (t < 0f || t > 1f)
            return false;

        hit = start + delta * t;
        return true;
    }

    private static bool TryRayCircle(Vector2 origin, Vector2 direction, Vector2 center, float radius, out Vector2 hit)
    {
        hit = default;
        var offset = origin - center;
        var b = Vector2.Dot(offset, direction);
        var c = Vector2.Dot(offset, offset) - radius * radius;
        var discriminant = b * b - c;
        if (discriminant < 0f)
            return false;

        var t = -b - MathF.Sqrt(discriminant);
        if (t < 0f)
            return false;

        hit = origin + direction * t;
        return true;
    }
}
