using System.Numerics;
using Content.Goobstation.Shared.Sandevistan;
using Content.Shared.Buckle;
using Content.Shared.Clothing;
using Content.Shared.Physics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Typan;

public sealed class TypanSuitGlitchSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly SharedContainerSystem _containers = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private const float Speed = 16f;
    private const float MinDistance = 3f;
    private const float MaxDistance = 5f;
    private const int Directions = 32;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TypanSuitGlitchComponent, ClothingGotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<TypanSuitGlitchComponent, ClothingGotUnequippedEvent>(OnUnequipped);
    }

    private void OnEquipped(Entity<TypanSuitGlitchComponent> suit, ref ClothingGotEquippedEvent args)
    {
        suit.Comp.Wearer = args.Wearer;
        suit.Comp.NextGlitch = _timing.CurTime + suit.Comp.Interval;
    }

    private void OnUnequipped(Entity<TypanSuitGlitchComponent> suit, ref ClothingGotUnequippedEvent args)
    {
        suit.Comp.Wearer = null;
        suit.Comp.Remaining = 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<TypanSuitGlitchComponent>();
        while (query.MoveNext(out var suit))
        {
            if (suit.Wearer is not { } wearer || (suit.Remaining <= 0 && _timing.CurTime < suit.NextGlitch))
                continue;

            if (!TryComp<PhysicsComponent>(wearer, out var body))
                continue;

            var trigger = _timing.CurTime >= suit.NextGlitch;
            if (trigger)
                suit.NextGlitch = _timing.CurTime + suit.Interval;

            var xform = Transform(wearer);
            if (!body.CanCollide || !body.Hard || xform.Anchored || _containers.IsEntityInContainer(wearer) || _buckle.IsBuckled(wearer))
            {
                suit.Remaining = 0;
                continue;
            }

            var bounds = _physics.GetHardAABB(wearer, body: body, xform: xform);
            if (trigger)
                ChoosePath(suit, body, xform.MapID, bounds);

            if (suit.Remaining <= 0)
                continue;

            // Recheck each step in case a door closes during the dash.
            var distance = MathF.Min(suit.Remaining, Speed * frameTime);
            var step = suit.Direction * distance;
            if (!Clear(body, xform.MapID, bounds.Union(bounds.Translated(step))))
            {
                suit.Remaining = 0;
                continue;
            }

            // Leave silhouettes only along the part of the dash that passed collision checks.
            var origin = _transform.GetWorldPosition(wearer);
            while (suit.DistanceToAfterimage < distance)
            {
                var position = origin + suit.Direction * suit.DistanceToAfterimage;
                var trail = Spawn(null, new MapCoordinates(position, xform.MapID));
                var image = EnsureComp<SandevistanAfterimageComponent>(trail);
                image.SourceEntity = wearer;
                image.Hue = 0.37f;
                image.DirectionOverride = xform.LocalRotation.GetCardinalDir();
                Dirty(trail, image);
                EnsureComp<TimedDespawnComponent>(trail).Lifetime = 0.25f;
                suit.DistanceToAfterimage += 0.6f;
            }

            suit.DistanceToAfterimage -= distance;
            suit.Remaining -= distance;
            _transform.SetWorldPosition(wearer, origin + step);
        }
    }

    private void ChoosePath(TypanSuitGlitchComponent suit, PhysicsComponent body, MapId map, Box2 bounds)
    {
        suit.Remaining = 0;
        var start = _random.NextAngle().ToVec();
        var target = _random.NextFloat(MinDistance, MaxDistance);
        for (var i = 0; i < Directions; i++)
        {
            var direction = new Angle(i * Math.Tau / Directions).RotateVec(start);
            var distance = 0f;
            // Sweep the entire body, including the gaps between samples.
            while (distance < target)
            {
                var next = MathF.Min(distance + 0.25f, target);
                var sweep = bounds.Translated(direction * distance).Union(bounds.Translated(direction * next));
                if (!Clear(body, map, sweep))
                    break;

                distance = next;
            }

            if (distance < MinDistance)
                continue;

            suit.DistanceToAfterimage = 0;
            suit.Direction = direction;
            suit.Remaining = distance;
            return;
        }
    }

    private bool Clear(PhysicsComponent body, MapId map, Box2 sweep)
    {
        var filter = new QueryFilter
        {
            LayerBits = body.CollisionLayer,
            MaskBits = body.CollisionMask | (int) CollisionGroup.Impassable,
        };
        return _lookup.ForEachFixtureIntersecting(map, sweep, ref body, new IgnoreWearer(), new FixtureQueryArgs(filter));
    }

    private readonly struct IgnoreWearer : IFixtureQueryCallback<PhysicsComponent>
    {
        public bool Invoke(ref PhysicsComponent body, in FixtureProxy fixture) => fixture.Body == body;
    }
}
