// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Goobstation.Wizard.TimeStop;
using Content.Shared.Interaction;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._Goobstation.Wizard.Projectiles;

public sealed class HomingProjectileSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly RotateToFaceSystem _rotate = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly INetManager _net = default!;

    private EntityQuery<TransformComponent> _xformQuery;
    private EntityQuery<FrozenComponent> _frozenQuery;

    public override void Initialize()
    {
        base.Initialize();

        _xformQuery = GetEntityQuery<TransformComponent>();
        _frozenQuery = GetEntityQuery<FrozenComponent>();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        var query =
            EntityQueryEnumerator<HomingProjectileComponent, PhysicsComponent, TransformComponent, FixturesComponent>();

        while (query.MoveNext(out var uid, out var homing, out var physics, out var xform, out var fix))
        {
            homing.HomingAccumulator += frameTime;

            if (homing.HomingAccumulator < homing.HomingTime)
                continue;

            var elapsed = homing.HomingAccumulator;
            homing.HomingAccumulator = homing.HomingTime > 0f ? homing.HomingAccumulator - homing.HomingTime : 0f;

            if (_frozenQuery.HasComp(uid))
                continue;

            if (homing.Target is not { } target || !_xformQuery.TryComp(target, out var targetXform))
                continue;

            var projectilePosition = _transform.GetMapCoordinates(xform);
            var targetPosition = _transform.GetMapCoordinates(targetXform);
            if (projectilePosition.MapId != targetPosition.MapId)
                continue;

            var targetVector = targetPosition.Position;
            if (HasComp<MapGridComponent>(target) && TryComp<PhysicsComponent>(target, out var targetBody))
                targetVector = Vector2.Transform(targetBody.LocalCenter, _transform.GetWorldMatrix(targetXform));

            var goalAngle = (targetVector - projectilePosition.Position).ToWorldAngle();

            var speed = float.MaxValue;
            if (homing.HomingSpeed != null)
                speed = MathHelper.DegreesToRadians(homing.HomingSpeed.Value);

            _rotate.TryRotateTo(uid, goalAngle, elapsed, homing.Tolerance, speed, xform);

            var projectileSpeed = physics.LinearVelocity.Length();
            var velocity = _transform.GetWorldRotation(xform).ToWorldVec() * projectileSpeed;
            _physics.SetLinearVelocity(uid, velocity, true, true, fix, physics);
        }
    }
}
