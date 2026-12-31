// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Goobstation.Wizard.Projectiles;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleConsoleSystem
{
    private readonly HashSet<EntityUid> _previousHarpoonGrids = new();
    private TimeSpan _nextHarpoonUiSync;

    private void InitializeHarpoon()
    {
        SubscribeLocalEvent<ShipHarpoonComponent, MapInitEvent>(OnHarpoonMapInit);
        SubscribeLocalEvent<ShipHarpoonComponent, AmmoShotEvent>(OnHarpoonAmmoShot);
        SubscribeLocalEvent<ShipHarpoonProjectileComponent, ProjectileHitEvent>(OnHarpoonProjectileHit);
    }

    private void OnHarpoonMapInit(EntityUid uid, ShipHarpoonComponent component, MapInitEvent args)
    {
        _appearance.SetData(uid, ShuttleTurretVisuals.Bearing, 0f);
    }

    private void OnHarpoonAmmoShot(EntityUid uid, ShipHarpoonComponent component, AmmoShotEvent args)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } sourceGrid || !HasComp<MapGridComponent>(sourceGrid))
            return;

        foreach (var projectile in args.FiredProjectiles)
        {
            if (TerminatingOrDeleted(projectile))
                continue;

            var shot = EnsureComp<ShipHarpoonProjectileComponent>(projectile);
            shot.SourceGrid = sourceGrid;
            shot.SourceHarpoon = uid;

            if (component.PendingTarget is { } target && TryComp<HomingProjectileComponent>(projectile, out var homing))
            {
                homing.Target = target;
                Dirty(projectile, homing);
            }
        }
    }

    private void OnHarpoonProjectileHit(EntityUid uid, ShipHarpoonProjectileComponent component, ref ProjectileHitEvent args)
    {
        // A harpoon hooks the hull instead of damaging it.
        args.Damage = new DamageSpecifier();

        if (ResolveHitGrid(args.Target) is { } targetGrid)
            TryLatchHarpoon(uid, component, targetGrid);

        if (!TerminatingOrDeleted(uid))
            QueueDel(uid);
    }

    private bool TryLatchHarpoon(EntityUid projectile, ShipHarpoonProjectileComponent shot, EntityUid targetGrid)
    {
        if (TerminatingOrDeleted(projectile) || targetGrid == shot.SourceGrid || TerminatingOrDeleted(targetGrid))
            return false;

        if (TerminatingOrDeleted(shot.SourceGrid) || TerminatingOrDeleted(shot.SourceHarpoon) ||
            !TryComp<ShipHarpoonComponent>(shot.SourceHarpoon, out var harpoonComp) ||
            Transform(shot.SourceHarpoon) is not { Anchored: true, ParentUid: var harpoonParent } || harpoonParent != shot.SourceGrid)
            return false;

        if (!HasComp<MapGridComponent>(targetGrid) ||
            !TryComp<PhysicsComponent>(targetGrid, out var targetBody) || targetBody.BodyType != BodyType.Dynamic ||
            !TryComp<PhysicsComponent>(shot.SourceGrid, out var sourceBody) || sourceBody.BodyType != BodyType.Dynamic ||
            !SameMap(targetGrid, shot.SourceGrid))
            return false;

        RemComp<ShipHarpoonTetherComponent>(targetGrid);
        var tether = AddComp<ShipHarpoonTetherComponent>(targetGrid);
        tether.SourceGrid = shot.SourceGrid;
        tether.SourceHarpoon = shot.SourceHarpoon;
        tether.ExpiresAt = _timing.CurTime + TimeSpan.FromSeconds(harpoonComp.TetherDuration);
        Dirty(targetGrid, tether);

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"Harpoon from {ToPrettyString(shot.SourceGrid)} latched onto {ToPrettyString(targetGrid)}");
        QueueDel(projectile);
        return true;
    }

    private void UpdateHarpoonProjectiles()
    {
        // Ship shells pass over deck fixtures and friendly-fire rules, so also hook once the bolt reaches the target hull bounds.
        var landed = new List<(EntityUid Projectile, ShipHarpoonProjectileComponent Shot, EntityUid TargetGrid)>();
        var query = EntityQueryEnumerator<ShipHarpoonProjectileComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var shot, out var xform))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (xform.GridUid is { } overGrid && overGrid != shot.SourceGrid && HasComp<MapGridComponent>(overGrid))
            {
                landed.Add((uid, shot, overGrid));
                continue;
            }

            if (!TryComp<HomingProjectileComponent>(uid, out var homing) || homing.Target is not { } target ||
                target == shot.SourceGrid || TerminatingOrDeleted(target) ||
                !TryComp<MapGridComponent>(target, out var mapGrid) || !TryComp(target, out TransformComponent? targetXform) ||
                targetXform.MapID != xform.MapID)
                continue;

            var localPos = Vector2.Transform(_transform.GetWorldPosition(xform), _transform.GetInvWorldMatrix(targetXform));
            if (mapGrid.LocalAABB.Contains(localPos))
                landed.Add((uid, shot, target));
        }

        foreach (var (uid, shot, targetGrid) in landed)
            TryLatchHarpoon(uid, shot, targetGrid);
    }

    private EntityUid? ResolveHitGrid(EntityUid hit)
    {
        if (TerminatingOrDeleted(hit))
            return null;

        if (HasComp<MapGridComponent>(hit))
            return hit;

        return Transform(hit).GridUid;
    }

    private bool SameMap(EntityUid a, EntityUid b)
    {
        var mapA = Transform(a).MapID;
        return mapA != MapId.Nullspace && mapA == Transform(b).MapID;
    }

    private void OnHarpoonMessage(EntityUid console, ShuttleConsoleComponent helm, ShuttleHarpoonMessage msg)
    {
        var pilot = msg.Actor;
        if (!helm.SubscribedPilots.Contains(pilot) || Transform(console).GridUid is not { } grid)
            return;

        if (msg.Release)
        {
            ReleaseTethersFromGrid(grid);
            SendCurrentOrderState(console, pilot, grid);
            return;
        }

        if (msg.Target == null || !TryGetEntity(msg.Target, out var target))
            return;

        if (!CanTrack(console, pilot, grid, target.Value, out var targetCenter))
        {
            _popup.PopupEntity(Loc.GetString("shuttle-combat-unavailable"), pilot, pilot);
            return;
        }

        var hasHarpoons = false;
        var reloading = false;
        var outOfRange = false;
        var blocked = false;
        var latched = false;
        var inactive = false;
        HashSet<EntityUid>? activeGuns = null;
        if (ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out _))
            activeGuns = ShuttleTurretLimit.GetActiveGuns(grid, EntityManager);

        var query = EntityQueryEnumerator<ShipHarpoonComponent, GunComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var harpoon, out var gun, out var xform))
        {
            if (TerminatingOrDeleted(uid) || !xform.Anchored || xform.ParentUid != grid)
                continue;

            hasHarpoons = true;
            if (activeGuns != null && !activeGuns.Contains(uid))
            {
                inactive = true;
                continue;
            }

            if (IsHarpoonLatched(uid))
            {
                latched = true;
                continue;
            }

            if (gun.NextFire > _timing.CurTime || _guns.GetAmmoCount(uid) <= 0)
            {
                reloading = true;
                continue;
            }

            var (origin, rotation) = _transform.GetWorldPositionRotation(xform);
            var offset = targetCenter - origin;
            if (offset.LengthSquared() <= 0.01f || offset.LengthSquared() > harpoon.Range * harpoon.Range)
            {
                outOfRange = true;
                continue;
            }

            if (!HasClearOwnFireLine(uid, xform, origin, offset))
            {
                blocked = true;
                continue;
            }

            if (xform.MapUid is not { } mapId || mapId == EntityUid.Invalid)
                continue;

            var aimAngle = offset.ToWorldAngle() - rotation;
            _appearance.SetData(uid, ShuttleTurretVisuals.Bearing, (float) aimAngle.Theta);
            harpoon.PendingTarget = target.Value;
            _adminLog.Add(LogType.Action, LogImpact.Medium,
                $"{ToPrettyString(pilot):user} fired ship harpoon from {ToPrettyString(grid)} at {ToPrettyString(target.Value)}");
            _guns.AttemptShoot(uid, (uid, gun), new EntityCoordinates(mapId, targetCenter));
            harpoon.PendingTarget = null;

            SendCurrentOrderState(console, pilot, grid);
            return;
        }

        if (!hasHarpoons)
            return;

        if (inactive && !latched && !reloading && !blocked && !outOfRange)
        {
            var limit = ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out var gunLimit) ? gunLimit : 0;
            _popup.PopupEntity(Loc.GetString("shuttle-turret-limit-reached", ("limit", limit)), pilot, pilot);
            return;
        }

        var reason = latched && !reloading
            ? "shuttle-combat-harpoon-already-latched"
            : reloading
                ? "shuttle-combat-harpoon-reloading"
                : blocked
                    ? "shuttle-combat-harpoon-blocked"
                    : outOfRange
                        ? "shuttle-combat-harpoon-out-of-range"
                        : "shuttle-combat-unavailable";
        _popup.PopupEntity(Loc.GetString(reason), pilot, pilot);
    }

    private void SendCurrentOrderState(EntityUid console, EntityUid pilot, EntityUid grid)
    {
        if (TryComp<ShuttleTargetComponent>(grid, out var order) && order.Console == console)
        {
            SendTargetState(console, pilot, order.Fire ? ShuttleTargetStatus.Firing : ShuttleTargetStatus.Tracking, order);
            return;
        }

        SendTargetState(console, pilot, ShuttleTargetStatus.Idle);
    }

    private int CountHarpoons(EntityUid grid)
    {
        HashSet<EntityUid>? activeGuns = null;
        if (ShuttleTurretLimit.TryGetGunLimit(grid, EntityManager, out _))
            activeGuns = ShuttleTurretLimit.GetActiveGuns(grid, EntityManager);

        var count = 0;
        var query = EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!TerminatingOrDeleted(uid) && xform.Anchored && xform.ParentUid == grid &&
                (activeGuns == null || activeGuns.Contains(uid)))
                count++;
        }

        return count;
    }

    private bool HasTetherFromGrid(EntityUid grid)
    {
        var query = EntityQueryEnumerator<ShipHarpoonTetherComponent>();
        while (query.MoveNext(out var target, out var tether))
        {
            if (!TerminatingOrDeleted(target) && tether.SourceGrid == grid)
                return true;
        }

        return false;
    }

    private bool IsHarpoonLatched(EntityUid harpoon)
    {
        var query = EntityQueryEnumerator<ShipHarpoonTetherComponent>();
        while (query.MoveNext(out var target, out var tether))
        {
            if (!TerminatingOrDeleted(target) && tether.SourceHarpoon == harpoon)
                return true;
        }

        return false;
    }

    private void ReleaseTethersFromGrid(EntityUid grid)
    {
        var toRelease = new List<EntityUid>();
        var query = EntityQueryEnumerator<ShipHarpoonTetherComponent>();
        while (query.MoveNext(out var target, out var tether))
        {
            if (!TerminatingOrDeleted(target) && tether.SourceGrid == grid)
                toRelease.Add(target);
        }

        foreach (var target in toRelease)
            RemComp<ShipHarpoonTetherComponent>(target);
    }

    private bool IsGridInFtl(EntityUid grid)
    {
        return TryComp<FTLComponent>(grid, out var ftl) && ftl.State is not (FTLState.Available or FTLState.Cooldown);
    }

    private bool ShouldBreakTether(EntityUid targetGrid, ShipHarpoonTetherComponent tether, TransformComponent targetXform, out ShipHarpoonComponent? harpoon, out float distance)
    {
        distance = 0f;
        harpoon = null;

        if (TerminatingOrDeleted(targetGrid) || TerminatingOrDeleted(tether.SourceGrid) || TerminatingOrDeleted(tether.SourceHarpoon))
            return true;

        if (!TryComp(tether.SourceGrid, out TransformComponent? sourceXform) ||
            sourceXform.MapID == MapId.Nullspace || sourceXform.MapID != targetXform.MapID || targetXform.MapID == MapId.Nullspace)
            return true;

        if (!TryComp<ShipHarpoonComponent>(tether.SourceHarpoon, out harpoon) ||
            !TryComp(tether.SourceHarpoon, out TransformComponent? harpoonXform) ||
            !harpoonXform.Anchored || harpoonXform.ParentUid != tether.SourceGrid)
            return true;

        if (tether.ExpiresAt <= _timing.CurTime || IsGridInFtl(targetGrid) || IsGridInFtl(tether.SourceGrid))
            return true;

        var sourcePos = TryComp<PhysicsComponent>(tether.SourceGrid, out var sourceBody)
            ? Vector2.Transform(sourceBody.LocalCenter, _transform.GetWorldMatrix(sourceXform))
            : _transform.GetWorldPosition(sourceXform);
        var targetPos = TryComp<PhysicsComponent>(targetGrid, out var body)
            ? Vector2.Transform(body.LocalCenter, _transform.GetWorldMatrix(targetXform))
            : _transform.GetWorldPosition(targetXform);
        distance = Vector2.Distance(sourcePos, targetPos);
        return distance > harpoon.BreakDistance;
    }

    private void UpdateHarpoons(float frameTime)
    {
        if (frameTime <= 0f)
            return;

        UpdateHarpoonProjectiles();

        var toBreak = new List<EntityUid>();
        var query = EntityQueryEnumerator<ShipHarpoonTetherComponent, TransformComponent>();
        while (query.MoveNext(out var targetGrid, out var tether, out var targetXform))
        {
            if (ShouldBreakTether(targetGrid, tether, targetXform, out var harpoon, out var distance) || harpoon == null)
            {
                toBreak.Add(targetGrid);
                continue;
            }

            if (distance <= harpoon.StopDistance || !TryComp<PhysicsComponent>(targetGrid, out var targetBody) ||
                targetBody.BodyType != BodyType.Dynamic || !TryComp(tether.SourceGrid, out TransformComponent? sourceXform))
                continue;

            var sourcePos = TryComp<PhysicsComponent>(tether.SourceGrid, out var sourceBody)
                ? Vector2.Transform(sourceBody.LocalCenter, _transform.GetWorldMatrix(sourceXform))
                : _transform.GetWorldPosition(sourceXform);
            var targetPos = Vector2.Transform(targetBody.LocalCenter, _transform.GetWorldMatrix(targetXform));
            var offset = sourcePos - targetPos;
            if (offset.LengthSquared() < 0.01f)
                continue;

            var direction = offset.Normalized();
            var desiredSpeed = Math.Clamp((distance - harpoon.StopDistance) * 1.5f, 0f, harpoon.ReelSpeed);
            var desiredVelocity = direction * desiredSpeed;
            var currentVelocity = _physics.GetMapLinearVelocity(new EntityCoordinates(targetGrid, targetBody.LocalCenter));
            var velocityDelta = desiredVelocity - currentVelocity;
            var maxDelta = harpoon.ReelAcceleration * frameTime;
            if (velocityDelta.LengthSquared() > maxDelta * maxDelta)
                velocityDelta = velocityDelta.Normalized() * maxDelta;

            var mass = MathF.Max(targetBody.FixturesMass, 1f);
            _physics.ApplyLinearImpulse(targetGrid, velocityDelta * mass, body: targetBody);
        }

        foreach (var targetGrid in toBreak)
        {
            if (!TerminatingOrDeleted(targetGrid))
                RemComp<ShipHarpoonTetherComponent>(targetGrid);
        }

        if (_timing.CurTime >= _nextHarpoonUiSync)
        {
            _nextHarpoonUiSync = _timing.CurTime + TimeSpan.FromSeconds(0.5);
            SyncHarpoonUiStates();
        }
    }

    private void SyncHarpoonUiStates()
    {
        var grids = new HashSet<EntityUid>(_previousHarpoonGrids);

        var tethers = EntityQueryEnumerator<ShipHarpoonTetherComponent>();
        while (tethers.MoveNext(out var target, out var tether))
        {
            if (!TerminatingOrDeleted(target) && !TerminatingOrDeleted(tether.SourceGrid))
                grids.Add(tether.SourceGrid);
        }

        var harpoons = EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (harpoons.MoveNext(out var uid, out _, out var xform))
        {
            if (!TerminatingOrDeleted(uid) && xform.GridUid is { } grid)
                grids.Add(grid);
        }

        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var console, out var helm, out var xform))
        {
            if (TerminatingOrDeleted(console) || xform.GridUid is not { } grid || !grids.Contains(grid) || HasComp<DroneConsoleComponent>(console))
                continue;

            foreach (var pilot in helm.SubscribedPilots)
                SendCurrentOrderState(console, pilot, grid);
        }

        _previousHarpoonGrids.Clear();
        foreach (var grid in grids)
            _previousHarpoonGrids.Add(grid);
    }
}
