// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.Vehicles;
using Content.Shared._NF.Vehicle.Components;
using Content.Shared.Buckle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client.Vehicles;

public sealed partial class VehicleSystem : SharedVehicleSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VehicleComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<VehicleComponent, MoveEvent>(OnMove);
    }

    private void OnAppearanceChange(Entity<VehicleComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null
            || !_appearance.TryGetData(ent, VehicleState.Animated, out bool animated)
            || !TryComp<SpriteComponent>(ent, out var spriteComp))
            return;

        SpritePos(ent);

        if (HasComp<HoverbikeComponent>(ent))
        {
            _sprite.LayerSetVisible((ent, spriteComp), "AutoAnimate", animated);
            _sprite.LayerSetVisible((ent, spriteComp), "HoverLights", animated);
            if (!animated)
                _sprite.SetOffset((ent, spriteComp), Vector2.Zero);
            return;
        }

        if (_sprite.TryGetLayer((ent, spriteComp), 0, out var layer, false))
            _sprite.LayerSetAutoAnimated(layer, animated);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var bikes = EntityQueryEnumerator<HoverbikeComponent, SpriteComponent, PhysicsComponent>();
        while (bikes.MoveNext(out var uid, out _, out var sprite, out var body))
        {
            var speed = Math.Clamp(body.LinearVelocity.Length() / 8f, 0f, 1f);
            var occupied = TryComp<StrapComponent>(uid, out var strap) && strap.BuckledEntities.Count > 0;
            var bob = occupied ? 0f : (0.5f + MathF.Sin((float) _timing.CurTime.TotalSeconds * 3f) * 0.5f) * (1f - speed);
            var dir = (Transform(uid).LocalRotation + _eye.CurrentEye.Rotation).GetCardinalDir();
            var offset = occupied ? HoverbikeSeatOffset(dir) : Vector2.Zero;
            offset.Y += bob / 32f;
            if (sprite.Offset != offset)
                _sprite.SetOffset((uid, sprite), offset);

            if (_sprite.TryGetLayer((uid, sprite), "AutoAnimate", out var jet, false) && jet.Visible)
            {
                var thrust = 0.35f + 0.65f * speed;
                _sprite.LayerSetColor(jet, jet.Color.WithAlpha(thrust));
            }
        }

        UpdateHoverbikeRiders();
    }

    private static Vector2 HoverbikeSeatOffset(Direction dir) => dir switch
    {
        // Move the hull under the rider like Frontier's directional offsets instead of lifting and cutting the rider.
        Direction.East => new Vector2(-0.06f, -0.1f),
        Direction.West => new Vector2(0.06f, -0.1f),
        _ => new Vector2(0f, -0.1f),
    };

    private void OnMove(Entity<VehicleComponent> ent, ref MoveEvent args)
    {
        SpritePos(ent);
    }

    private void SpritePos(Entity<VehicleComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp)
            || !_appearance.TryGetData(ent, VehicleState.DrawOver, out _))
            return;

        _sprite.SetDrawDepth((ent, spriteComp), (int)Content.Shared.DrawDepth.DrawDepth.Objects);

        if (ent.Comp.RenderOver == VehicleRenderOver.None)
            return;

        var dir = (Transform(ent).LocalRotation + _eye.CurrentEye.Rotation).GetCardinalDir();
        var renderOverFlag = dir switch
        {
            Direction.North => VehicleRenderOver.North,
            Direction.NorthEast => VehicleRenderOver.NorthEast,
            Direction.East => VehicleRenderOver.East,
            Direction.SouthEast => VehicleRenderOver.SouthEast,
            Direction.South => VehicleRenderOver.South,
            Direction.SouthWest => VehicleRenderOver.SouthWest,
            Direction.West => VehicleRenderOver.West,
            Direction.NorthWest => VehicleRenderOver.NorthWest,
            _ => VehicleRenderOver.None,
        };

        if ((ent.Comp.RenderOver & renderOverFlag) == renderOverFlag)
            _sprite.SetDrawDepth((ent, spriteComp), (int) Content.Shared.DrawDepth.DrawDepth.OverMobs);
    }
}
