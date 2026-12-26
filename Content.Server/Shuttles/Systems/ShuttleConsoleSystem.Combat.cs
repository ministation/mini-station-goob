// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Database;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleConsoleSystem
{
    [Dependency] private readonly GunSystem _guns = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;

    private const float TrackingInterval = 0.05f;
    private const double TurnStep = Math.PI * TrackingInterval;
    private TimeSpan _nextTracking;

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

        if (msg.Target == null)
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Idle);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Idle);
            return;
        }

        if (!TryGetEntity(msg.Target, out var target) ||
            !CanTrack(console, pilot, grid, target.Value, out _) ||
            !HasHelm(target.Value) ||
            msg.Fire && existing?.Target != target.Value)
        {
            if (existing != null)
                ClearTarget(grid, existing, ShuttleTargetStatus.Lost);
            else
                SendTargetState(console, pilot, ShuttleTargetStatus.Lost);
            return;
        }

        var order = existing ?? AddComp<ShuttleTargetComponent>(grid);
        if (msg.Fire && !order.Fire)
            _adminLog.Add(LogType.Action, LogImpact.High,
                $"{ToPrettyString(pilot):user} enabled automatic fire from {ToPrettyString(grid)} at {ToPrettyString(target.Value)}");

        order.Console = console;
        order.Pilot = pilot;
        order.Target = target.Value;
        order.Fire = msg.Fire;
        order.Guns = 0; // Acknowledge after counting the mounted guns on the next tracking tick.
    }

    // All grids, even debris, get ShuttleComponent. Require a real helm at acquisition.
    private bool HasHelm(EntityUid target)
    {
        var query = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.Anchored && xform.ParentUid == target && !HasComp<DroneConsoleComponent>(uid))
                return true;
        }

        return false;
    }

    private bool CanTrack(EntityUid console, EntityUid pilot, EntityUid grid, EntityUid target, out Vector2 position)
    {
        position = default;
        if (target == grid || TerminatingOrDeleted(target) || TerminatingOrDeleted(console) ||
            !TryComp<PilotComponent>(pilot, out var control) || control.Console != console ||
            !_ui.IsUiOpen(console, ShuttleConsoleUiKey.Key, pilot) ||
            !TryComp<ShuttleConsoleComponent>(console, out var helm) || !helm.SubscribedPilots.Contains(pilot) ||
            HasComp<DroneConsoleComponent>(console) || !this.IsPowered(console, EntityManager) ||
            !TryComp<RadarConsoleComponent>(console, out var radar) ||
            !_blocker.CanInteract(pilot, console) || !_blocker.CanAttack(pilot) ||
            !IsShip(grid) || !IsShip(target) ||
            !TryComp<PhysicsComponent>(target, out var body) || body.BodyType != BodyType.Dynamic ||
            !_shuttle.CanDraw(target, body))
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
        var range = Math.Min(ShuttleTurretComponent.Range, radar.MaxRange);
        return range > 0 && Vector2.DistanceSquared(_transform.GetWorldPosition(source), position) <= range * range;
    }

    private bool IsShip(EntityUid grid)
    {
        return HasComp<MapGridComponent>(grid) && TryComp<ShuttleComponent>(grid, out var ship) && ship.Enabled &&
               !HasComp<TradeStationComponent>(grid) &&
               (!TryComp<FTLComponent>(grid, out var ftl) || ftl.State is FTLState.Available or FTLState.Cooldown) &&
               (_station.GetOwningStation(grid) is not { } station || _station.GetLargestGrid(station) != grid);
    }

    private void UpdateTargets()
    {
        if (_timing.CurTime < _nextTracking)
            return;

        _nextTracking = _timing.CurTime + TimeSpan.FromSeconds(TrackingInterval);
        var lost = new List<(EntityUid Grid, ShuttleTargetComponent Order)>();
        var orders = EntityQueryEnumerator<ShuttleTargetComponent>();
        while (orders.MoveNext(out var grid, out var order))
        {
            if (!CanTrack(order.Console, order.Pilot, grid, order.Target, out var position))
            {
                lost.Add((grid, order));
                continue;
            }

            var velocity = TryComp<PhysicsComponent>(order.Target, out var targetBody)
                ? _physics.GetMapLinearVelocity(new EntityCoordinates(order.Target, targetBody.LocalCenter))
                : Vector2.Zero;
            var count = 0;
            var turrets = EntityQueryEnumerator<ShuttleTurretComponent, GunComponent, TransformComponent>();
            while (turrets.MoveNext(out var uid, out _, out var gun, out var xform))
            {
                if (!xform.Anchored || xform.ParentUid != grid || TerminatingOrDeleted(uid))
                    continue;

                count++;
                TrackTarget(uid, gun, xform, position, velocity, order.Fire);
            }

            if (count == 0)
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

            var guns = EntityQueryEnumerator<ShuttleTurretComponent, GunComponent, TransformComponent>();
            var hasGuns = false;
            while (guns.MoveNext(out var uid, out _, out _, out var xform))
            {
                if (!TerminatingOrDeleted(uid) && xform.Anchored && xform.ParentUid == grid)
                {
                    hasGuns = true;
                    break;
                }
            }

            ClearTarget(grid, order, hasGuns ? ShuttleTargetStatus.Lost : ShuttleTargetStatus.NoGuns);
        }
    }

    private void TrackTarget(EntityUid uid, GunComponent gun, TransformComponent xform, Vector2 target, Vector2 velocity, bool fire)
    {
        var (origin, rotation) = _transform.GetWorldPositionRotation(xform);
        var offset = target - origin;
        var distanceSq = offset.LengthSquared();
        if (distanceSq < 0.01f || gun.ProjectileSpeedModified <= 0f)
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
        var step = Math.Clamp(delta.Theta, -TurnStep, TurnStep);
        _appearance.SetData(uid, ShuttleTurretVisuals.Bearing, (float)(bearing + step));

        if (fire && Math.Abs(delta.Theta) <= 0.02 && gun.NextFire <= _timing.CurTime &&
            _guns.GetAmmoCount(uid) > 0 && xform.MapUid is { } map)
            _guns.AttemptShoot(uid, (uid, gun), new EntityCoordinates(map, origin + aim));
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
        if (!TerminatingOrDeleted(console) && !TerminatingOrDeleted(pilot))
            _ui.ServerSendUiMessage(console, ShuttleConsoleUiKey.Key,
                new ShuttleTargetState(status, GetNetEntity(order?.Target), order?.Guns ?? 0), pilot);
    }
}
