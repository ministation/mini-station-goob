// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server._Mini.TypanWar;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Damage.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Goobstation.Wizard.Projectiles;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Database;
using Content.Shared.Physics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleConsoleSystem
{
    [Dependency] private readonly GunSystem _guns = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    private const double TurnRate = Math.PI; // radians per second
    private const float AimCheckInterval = 1.5f;
    private const int OwnFireLineMask = (int) (CollisionGroup.Impassable | CollisionGroup.BulletImpassable);
    private TimeSpan _lastTracking;

    private void InitializeCombat()
    {
        _lastTracking = _timing.CurTime;
        SubscribeLocalEvent<ShuttleTurretComponent, GunMuzzleFlashAttemptEvent>(OnShipWeaponFlash);
        SubscribeLocalEvent<ShipHarpoonComponent, GunMuzzleFlashAttemptEvent>(OnShipWeaponFlash);
        SubscribeLocalEvent<ShuttleTurretComponent, AmmoShotEvent>(OnTurretAmmoShot);
        InitializeHarpoon();
    }

    private void OnShipWeaponFlash(EntityUid uid, Component component, ref GunMuzzleFlashAttemptEvent args)
    {
        // Replace the handheld flash with one attached to the rotating barrel.
        args.Cancelled = true;
        RaiseNetworkEvent(new ShuttleWeaponFiredEvent(GetNetEntity(uid)), Filter.Pvs(uid, entityManager: EntityManager));
    }

    private void OnTurretAmmoShot(EntityUid uid, ShuttleTurretComponent turret, AmmoShotEvent args)
    {
        if (args.FiredProjectiles.Count == 0 ||
            Transform(uid).GridUid is not { } grid ||
            !TryComp<ShuttleTargetComponent>(grid, out var order) ||
            order.Target is not { } target ||
            TerminatingOrDeleted(target))
        {
            return;
        }

        foreach (var projectile in args.FiredProjectiles)
        {
            if (TerminatingOrDeleted(projectile) || !TryComp<HomingProjectileComponent>(projectile, out var homing))
                continue;

            homing.Target = target;
            Dirty(projectile, homing);
        }
    }

    private void OnTargetMessage(EntityUid console, ShuttleConsoleComponent helm, ShuttleTargetMessage msg)
    {
        var pilot = msg.Actor;
        if (!helm.SubscribedPilots.Contains(pilot) || Transform(console).GridUid is not { } grid)
            return;

        if (TryComp<ShuttleTargetComponent>(grid, out var existing) &&
            (existing.Pilot != pilot || existing.Console != console))
        {
            SendTargetState(console, pilot, ShuttleTargetStatus.Busy);
            return;
        }

        if (msg.Target == null && msg.Point == null)
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Idle);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Idle);
            return;
        }

        if (msg.Target == null)
        {
            HandlePointOrder(console, pilot, grid, existing, msg.Point!.Value, msg.Fire);
            return;
        }

        if (!TryGetEntity(msg.Target, out var target) ||
            !CanTrack(console, pilot, grid, target.Value, out _))
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Unavailable);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Unavailable);
            return;
        }

        var order = existing ?? AddComp<ShuttleTargetComponent>(grid);
        order.Guns = CountTurrets(grid);
        var fire = msg.Fire && order.Guns > 0;
        if (fire && !order.Fire)
            _adminLog.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(pilot):user} enabled automatic fire from {ToPrettyString(grid)} at {ToPrettyString(target.Value)}");

        order.Console = console;
        order.Pilot = pilot;
        order.Target = target.Value;
        order.Point = null;
        order.Fire = fire;
        SendTargetState(console, pilot, fire ? ShuttleTargetStatus.Firing : ShuttleTargetStatus.Tracking, order);
    }

    private void HandlePointOrder(EntityUid console, EntityUid pilot, EntityUid grid,
        ShuttleTargetComponent? existing, NetCoordinates pointNet, bool fireRequested)
    {
        if (!TryGetEntity(pointNet.NetEntity, out _))
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Unavailable);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Unavailable);
            return;
        }

        var point = _transform.ToMapCoordinates(GetCoordinates(pointNet));
        if (!CanTrackPoint(console, pilot, grid, point, out _, requirePilot: true))
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Unavailable);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Unavailable);
            return;
        }

        var guns = CountTurrets(grid);
        if (guns == 0)
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.NoGuns);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.NoGuns);
            return;
        }

        var order = existing ?? AddComp<ShuttleTargetComponent>(grid);
        if (fireRequested && !order.Fire)
            _adminLog.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(pilot):user} enabled automatic fire from {ToPrettyString(grid)} at ({point.Position.X:0.0}, {point.Position.Y:0.0})");

        order.Console = console;
        order.Pilot = pilot;
        order.Target = null;
        order.Point = point;
        order.Fire = fireRequested;
        order.Guns = guns;
        SendTargetState(console, pilot, fireRequested ? ShuttleTargetStatus.Firing : ShuttleTargetStatus.Tracking, order);
    }

    private int CountTurrets(EntityUid grid)
    {
        HashSet<EntityUid>? activeGuns = null;
        if (ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out _))
            activeGuns = ShuttleTurretLimit.GetActiveGuns(grid, EntityManager);

        var count = 0;
        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var uid, out _, out var xform))
        {
            if (!TerminatingOrDeleted(uid) && xform.Anchored && xform.ParentUid == grid &&
                (activeGuns == null || activeGuns.Contains(uid)))
                count++;
        }

        return count;
    }

    private float GetGridMaxRange(EntityUid grid)
    {
        HashSet<EntityUid>? activeGuns = null;
        if (ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out _))
            activeGuns = ShuttleTurretLimit.GetActiveGuns(grid, EntityManager);

        var max = ShuttleTurretComponent.DefaultRange;
        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var uid, out var turret, out var xform))
        {
            if (!TerminatingOrDeleted(uid) && xform.Anchored && xform.ParentUid == grid &&
                (activeGuns == null || activeGuns.Contains(uid)))
                max = MathF.Max(max, turret.Range);
        }

        return max;
    }

    private bool CanTrack(EntityUid console, EntityUid pilot, EntityUid grid, EntityUid target,
        out Vector2 position, bool requirePilot = true)
    {
        position = default;
        if (target == grid || TerminatingOrDeleted(target) || TerminatingOrDeleted(console) ||
            !TryComp<ShuttleConsoleComponent>(console, out var helm) ||
            HasComp<DroneConsoleComponent>(console) || !this.IsPowered(console, EntityManager) ||
            !HasComp<RadarConsoleComponent>(console) ||
            !IsCombatGrid(grid) || !IsCombatGrid(target) ||
            !TryComp<PhysicsComponent>(target, out var body) ||
            !_shuttle.CanDraw(target, body))
            return false;

        if (requirePilot &&
            (!TryComp<PilotComponent>(pilot, out var control) || control.Console != console ||
             !_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key, pilot) ||
             !helm.SubscribedPilots.Contains(pilot) ||
             !_blocker.CanInteract(pilot, console) || !_blocker.CanAttack(pilot)))
            return false;

        var source = Transform(console);
        var destination = Transform(target);
        TypanWarSide? side = null;
        if (_sector.TryGetObserverSide(console, out var observedSide))
            side = observedSide;
        if (!source.Anchored || source.ParentUid != grid || source.MapID == MapId.Nullspace ||
            source.MapID != destination.MapID ||
            _sector.IsHiddenFrom(target, side, console))
            return false;

        position = Vector2.Transform(body.LocalCenter, _transform.GetWorldMatrix(destination));
        var range = GetGridMaxRange(grid);
        return range > 0 && Vector2.DistanceSquared(_transform.GetWorldPosition(source), position) <= range * range;
    }

    private bool CanTrackPoint(EntityUid console, EntityUid pilot, EntityUid grid, MapCoordinates point,
        out Vector2 position, bool requirePilot = true)
    {
        position = point.Position;
        if (TerminatingOrDeleted(console) ||
            !TryComp<ShuttleConsoleComponent>(console, out var helm) ||
            HasComp<DroneConsoleComponent>(console) || !this.IsPowered(console, EntityManager) ||
            !HasComp<RadarConsoleComponent>(console) ||
            !IsCombatGrid(grid))
            return false;

        if (requirePilot &&
            (!TryComp<PilotComponent>(pilot, out var control) || control.Console != console ||
             !_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key, pilot) ||
             !helm.SubscribedPilots.Contains(pilot) ||
             !_blocker.CanInteract(pilot, console) || !_blocker.CanAttack(pilot)))
            return false;

        var source = Transform(console);
        if (!source.Anchored || source.ParentUid != grid || source.MapID == MapId.Nullspace ||
            source.MapID != point.MapId)
            return false;

        var range = GetGridMaxRange(grid);
        return range > 0 && Vector2.DistanceSquared(_transform.GetWorldPosition(source), point.Position) <= range * range;
    }

    /// <summary>
    /// Any grid can shoot or be shot at; only grids in FTL transit are excluded.
    /// </summary>
    private bool IsCombatGrid(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) &&
               (!TryComp<FTLComponent>(grid, out var ftl) || ftl.State is FTLState.Available or FTLState.Cooldown);
    }

    private void UpdateTargets()
    {
        // Run every tick so NextFire is not quantized to a 50 ms grid (uneven bursts at 30 Hz).
        var dt = Math.Clamp((float) (_timing.CurTime - _lastTracking).TotalSeconds, 0.001f, 0.25f);
        _lastTracking = _timing.CurTime;
        var lost = new List<(EntityUid Grid, ShuttleTargetComponent Order)>();
        var orders = EntityQueryEnumerator<ShuttleTargetComponent>();
        while (orders.MoveNext(out var grid, out var order))
        {
            Vector2 aimPosition;
            Vector2 velocity;
            if (order.Point is { } point)
            {
                if (!CanTrackPoint(order.Console, order.Pilot, grid, point, out aimPosition, requirePilot: !order.Fire))
                {
                    lost.Add((grid, order));
                    continue;
                }

                velocity = Vector2.Zero;
            }
            else
            {
                if (order.Target is not { } target ||
                    !CanTrack(order.Console, order.Pilot, grid, target, out var position, requirePilot: !order.Fire))
                {
                    lost.Add((grid, order));
                    continue;
                }

                velocity = TryComp<PhysicsComponent>(target, out var targetBody)
                    ? _physics.GetMapLinearVelocity(new EntityCoordinates(target, targetBody.LocalCenter))
                    : Vector2.Zero;
                aimPosition = GetAimPosition(order, position);
            }

            HashSet<EntityUid>? activeGuns = null;
            if (ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out _))
                activeGuns = ShuttleTurretLimit.GetActiveGuns(grid, EntityManager);
            var count = 0;
            var turrets = EntityQueryEnumerator<ShuttleTurretComponent, GunComponent, TransformComponent>();
            while (turrets.MoveNext(out var uid, out var turret, out var gun, out var xform))
            {
                if (!xform.Anchored || xform.ParentUid != grid || TerminatingOrDeleted(uid))
                    continue;

                var active = activeGuns == null || activeGuns.Contains(uid);
                if (active)
                    count++;
                TrackTarget(uid, turret, gun, xform, aimPosition, velocity, order.Fire && active, dt);
            }

            if (count == 0 && CountHarpoons(grid) == 0)
            {
                lost.Add((grid, order));
                continue;
            }

            if (count != order.Guns)
            {
                order.Guns = count;
                SendTargetState(order.Console, order.Pilot,
                    order.Fire ? ShuttleTargetStatus.Firing : ShuttleTargetStatus.Tracking, order);
            }
        }

        foreach (var (grid, order) in lost)
        {
            if (!TryComp<ShuttleTargetComponent>(grid, out var current) || current != order)
                continue;

            ClearTarget(grid, order,
                CountTurrets(grid) > 0 || CountHarpoons(grid) > 0 ? ShuttleTargetStatus.Lost : ShuttleTargetStatus.NoGuns);
        }
    }

    private Vector2 GetAimPosition(ShuttleTargetComponent order, Vector2 center)
    {
        if (order.Point != null || !order.Fire || order.Target is not { } target ||
            TerminatingOrDeleted(target) ||
            !TryComp<TransformComponent>(target, out var targetXform) ||
            !TryComp<TransformComponent>(order.Console, out var consoleXform))
        {
            order.AimLocal = null;
            return center;
        }

        var matrix = _transform.GetWorldMatrix(targetXform);
        if (_timing.CurTime >= order.NextAimCheck)
        {
            order.NextAimCheck = _timing.CurTime + TimeSpan.FromSeconds(AimCheckInterval);
            var origin = _transform.GetWorldPosition(consoleXform);
            var current = order.AimLocal is { } local ? Vector2.Transform(local, matrix) : center;

            // Keep the current point while shells still meet hull or structures there. Once a line is punched
            // clean through (ray reaches the aim point and flies on), move to intact structures elsewhere.
            if (!HitsTargetStructure(targetXform.MapID, origin, current, target))
                order.AimLocal = FindTargetStructureAim(targetXform.MapID, origin, current, target, matrix);
        }

        return order.AimLocal is { } aimLocal ? Vector2.Transform(aimLocal, matrix) : center;
    }

    private bool IsTargetStructure(EntityUid uid, EntityUid targetGrid)
    {
        return uid != targetGrid &&
               HasComp<DamageableComponent>(uid) &&
               TryComp<TransformComponent>(uid, out var tx) &&
               tx.GridUid == targetGrid &&
               tx.Anchored;
    }

    private bool HitsTargetStructure(MapId mapId, Vector2 origin, Vector2 point, EntityUid targetGrid)
    {
        var offset = point - origin;
        var distance = offset.Length();
        if (distance < 0.01f)
            return true;

        var ray = new CollisionRay(origin, offset / distance, OwnFireLineMask);
        foreach (var _ in _physics.IntersectRayWithPredicate(
                     mapId,
                     ray,
                     maxLength: distance + 0.5f,
                     predicate: uid => !IsTargetStructure(uid, targetGrid),
                     returnOnFirstHit: true))
        {
            return true;
        }

        return false;
    }

    private Vector2? FindTargetStructureAim(MapId mapId, Vector2 origin, Vector2 avoidPoint,
        EntityUid targetGrid, Matrix3x2 worldMatrix)
    {
        if (!TryComp<MapGridComponent>(targetGrid, out var mapGrid))
            return null;

        var found = new HashSet<EntityUid>();
        _lookup.GetEntitiesIntersecting(targetGrid, worldMatrix.TransformBox(mapGrid.LocalAABB), found, LookupFlags.Uncontained);
        var candidates = new List<EntityUid>(found.Count);
        foreach (var uid in found)
        {
            if (IsTargetStructure(uid, targetGrid))
                candidates.Add(uid);
        }

        if (candidates.Count == 0)
            return null;

        Vector2? fallback = null;
        var tries = Math.Min(candidates.Count, 32);
        for (var i = 0; i < tries; i++)
        {
            var candidate = candidates[_random.Next(candidates.Count)];
            var pos = _transform.GetWorldPosition(Transform(candidate));
            fallback ??= pos;
            // Prefer another spot rather than the edge of the hole just shot through.
            if (Vector2.DistanceSquared(pos, avoidPoint) < 4f)
                continue;
            if (HitsTargetStructure(mapId, origin, pos, targetGrid))
                return Matrix3x2.Invert(worldMatrix, out var inv) ? Vector2.Transform(pos, inv) : null;
        }

        // Structures remain but none passed the console ray cleanly (or all sit near the hole):
        // still aim at an actual structure rather than shooting through the empty corridor.
        var chosen = fallback ?? _transform.GetWorldPosition(Transform(candidates[0]));
        return Matrix3x2.Invert(worldMatrix, out var inverse) ? Vector2.Transform(chosen, inverse) : null;
    }

    private void TrackTarget(EntityUid uid, ShuttleTurretComponent turret, GunComponent gun, TransformComponent xform,
        Vector2 target, Vector2 velocity, bool fire, float dt)
    {
        var (origin, rotation) = _transform.GetWorldPositionRotation(xform);
        var offset = target - origin;
        var distanceSq = offset.LengthSquared();
        var rangeSq = turret.Range * turret.Range;
        if (distanceSq < 0.01f || distanceSq > rangeSq || gun.ProjectileSpeedModified <= 0f)
            return;

        // GunSystem adds the launch grid velocity. Solve |offset + relative * t| = speed * t.
        var relative = velocity - _physics.GetMapLinearVelocity(xform.Coordinates);
        var closing = Vector2.Dot(offset, relative);
        var speed = gun.ProjectileSpeedModified;
        var discriminant = closing * closing + distanceSq * (speed * speed - relative.LengthSquared());
        if (discriminant < 0 || MathF.Sqrt(discriminant) - closing <= 0)
            return;

        var time = distanceSq / (MathF.Sqrt(discriminant) - closing);
        var aim = offset + relative * time;
        _appearance.TryGetData<float>(uid, ShuttleTurretVisuals.Bearing, out var bearing);
        var delta = Angle.ShortestDistance(new Angle(bearing), aim.ToWorldAngle() - rotation);
        var maxTurn = (float) (TurnRate * dt);
        var step = Math.Clamp(delta.Theta, -maxTurn, maxTurn);
        _appearance.SetData(uid, ShuttleTurretVisuals.Bearing, (float)(bearing + step));

        if (fire && aim.LengthSquared() <= rangeSq && Math.Abs(delta.Theta) <= 0.02 && gun.NextFire <= _timing.CurTime &&
            _guns.GetAmmoCount(uid) > 0 && xform.MapUid is { } map &&
            HasClearOwnFireLine(uid, xform, origin, aim))
            _guns.AttemptShoot(uid, (uid, gun), new EntityCoordinates(map, origin + aim));
    }

    /// <summary>
    /// Own hull, people, consoles, machines and other turrets all stop shells, so a turret only fires
    /// when the line to its aim point crosses nothing on its own grid.
    /// </summary>
    private bool HasClearOwnFireLine(EntityUid weapon, TransformComponent xform, Vector2 origin, Vector2 aim)
    {
        if (xform.GridUid is not { } grid || aim.LengthSquared() <= 0.01f)
            return false;

        var ray = new CollisionRay(origin, aim.Normalized(), OwnFireLineMask);

        bool Ignores(EntityUid entity, EntityUid stateWeapon)
        {
            if (entity == stateWeapon || entity == grid)
                return true;

            return Transform(entity).GridUid != grid;
        }

        foreach (var _ in _physics.IntersectRayWithPredicate(
                     xform.MapID,
                     ray,
                     weapon,
                     Ignores,
                     aim.Length(),
                     returnOnFirstHit: true))
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Restores the selected target on the client when a pilot reopens the console while an
    /// automatic fire order is still running. A pilot who left the console may hand it over.
    /// </summary>
    private void SyncTargetState(EntityUid console, EntityUid pilot)
    {
        if (!TryComp<ShuttleConsoleComponent>(console, out var helm) ||
            !helm.SubscribedPilots.Contains(pilot) ||
            Transform(console).GridUid is not { } grid)
        {
            return;
        }

        if (!TryComp<ShuttleTargetComponent>(grid, out var order) || order.Console != console)
        {
            SendTargetState(console, pilot, ShuttleTargetStatus.Idle);
            return;
        }

        if (order.Pilot != pilot && !helm.SubscribedPilots.Contains(order.Pilot))
            order.Pilot = pilot;

        if (order.Pilot == pilot)
            SendTargetState(console, pilot, order.Fire ? ShuttleTargetStatus.Firing : ShuttleTargetStatus.Tracking, order);
    }

    private void ClearTarget(EntityUid grid, ShuttleTargetComponent? order, ShuttleTargetStatus status)
    {
        if (order == null)
            return;

        RemComp<ShuttleTargetComponent>(grid);
        SendTargetState(order.Console, order.Pilot, status);
    }

    private void SendTargetState(EntityUid console, EntityUid pilot, ShuttleTargetStatus status, ShuttleTargetComponent? order = null)
    {
        if (TerminatingOrDeleted(console) || TerminatingOrDeleted(pilot) ||
            !TryComp<PilotComponent>(pilot, out var control) || control.Console != console ||
            !_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key, pilot))
            return;

        var grid = Transform(console).GridUid;
        var guns = grid is { } gunGrid ? CountTurrets(gunGrid) : 0;
        var harpoons = grid is { } harpoonGrid ? CountHarpoons(harpoonGrid) : 0;
        var harpoonTethered = grid is { } tetherGrid && HasTetherFromGrid(tetherGrid);
        var targetNet = order?.Target is { } targetUid ? GetNetEntity(targetUid) : (NetEntity?)null;
        NetCoordinates? pointNet = null;
        if (order?.Point is { } point)
            pointNet = GetNetCoordinates(_transform.ToCoordinates(point));
        _ui.ServerSendUiMessage(console, ShuttleConsoleUiKey.Key,
            new ShuttleTargetState(status, targetNet, guns, harpoons, harpoonTethered, pointNet), pilot);
    }
}
