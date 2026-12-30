// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Graphics;
using Content.Shared._NF.Vehicle.Components;
using Content.Shared.Buckle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Client.Vehicles;

public sealed partial class VehicleSystem
{
    private static readonly ProtoId<ShaderPrototype> RiderShader = "HoverbikeRider";
    private const string RiderShaderId = "hoverbike-rider";
    private const float RiderCut = -2f;
    private const float RiderLift = 3f;

    private readonly Dictionary<EntityUid, Vector2> _riderBaseOffsets = new();

    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private void InitializeHoverbikeRider()
    {
        SubscribeLocalEvent<BuckleComponent, BeforePostShaderRenderEvent>(OnRiderRender);
        // ComponentShutdown is already handled by SharedBuckleSystem, and Robust allows one handler per component event.
        SubscribeLocalEvent<BuckleComponent, EntityTerminatingEvent>(OnRiderBuckleTerminating);
    }

    private void UpdateHoverbikeRiders()
    {
        var query = EntityQueryEnumerator<BuckleComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var buckle, out var riderSprite))
        {
            var onHoverbike = buckle.BuckledTo is { } strap
                && HasComp<HoverbikeComponent>(strap);

            SetRiderShader(riderSprite, onHoverbike);
            if (onHoverbike && TryComp<SpriteComponent>(buckle.BuckledTo!.Value, out var bike))
            {
                // The vehicle itself must cover the rider, including when turning diagonally.
                var depth = bike.DrawDepth - 1;
                if (riderSprite.DrawDepth != depth)
                    _sprite.SetDrawDepth((uid, riderSprite), depth);

                // The rider sits 1 px to the left of the hull center on a buckled strap; nudge screen-right by 1 px.
                if (!_riderBaseOffsets.TryGetValue(uid, out var baseOffset))
                    _riderBaseOffsets[uid] = baseOffset = riderSprite.Offset;

                var eyeRotation = _eye.CurrentEye.Rotation;
                var worldRotation = _transform.GetWorldRotation(uid);
                // Front (South) and back (North) views sit 1 sprite pixel further left than side views.
                var spriteAngle = (worldRotation + eyeRotation).Reduced().FlipPositive();
                var spriteDir = SpriteComponent.Layer.GetDirection(RsiDirectionType.Dir4, spriteAngle);
                var shiftPixels = spriteDir is RsiDirection.South or RsiDirection.North ? 0f : 1f;
                var screenDelta = new Vector2(shiftPixels / 32f, 0f);
                var localDelta = riderSprite.NoRotation
                    ? screenDelta
                    : (-worldRotation).RotateVec((-eyeRotation).RotateVec(screenDelta));
                var offset = baseOffset + localDelta;
                if (riderSprite.Offset != offset)
                    _sprite.SetOffset((uid, riderSprite), offset);
            }
            else if (_riderBaseOffsets.Remove(uid, out var savedOffset))
            {
                if (riderSprite.Offset != savedOffset)
                    _sprite.SetOffset((uid, riderSprite), savedOffset);
            }
        }
    }

    private void SetRiderShader(SpriteComponent sprite, bool active)
    {
        var hasShader = _sprite.TryGetPostShader(sprite, RiderShaderId, out var entry);
        if (hasShader == active)
            return;

        if (hasShader)
        {
            entry.Shader.Dispose();
            _sprite.RemovePostShader(sprite, RiderShaderId);
        }

        if (!active)
            return;

        // Instance() is immutable, and shader parameters are set per rider on render.
        var shader = _prototype.Index(RiderShader).InstanceUnique();
        _sprite.SetPostShader(sprite, new SpriteComponent.PostShaderArgs(RiderShaderId, shader)
        {
            RaiseShaderEvent = true,
            Before = ContentPostShaderIds.BeforeOutlines,
        });
    }

    private void OnRiderBuckleTerminating(Entity<BuckleComponent> ent, ref EntityTerminatingEvent args)
    {
        _riderBaseOffsets.Remove(ent.Owner);
        if (TryComp<SpriteComponent>(ent, out var sprite))
            SetRiderShader(sprite, false);
    }

    private void OnRiderRender(Entity<BuckleComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        if (args.Id != RiderShaderId || args.Viewport.Eye == null)
            return;

        var sprite = args.Sprite;
        var matrix = args.Viewport.GetWorldToLocalMatrix();
        var pixelsPerMeter = Vector2.TransformNormal(Vector2.UnitY, matrix).Length();
        var eyeRotation = args.Viewport.Eye.Rotation;
        var (worldPosition, worldRotation) = _transform.GetWorldPositionRotation(ent);

        var origin = worldPosition;
        if (sprite.Offset != Vector2.Zero)
        {
            origin += sprite.NoRotation
                ? (-eyeRotation).RotateVec(sprite.Offset)
                : worldRotation.RotateVec(sprite.Offset);
        }

        var local = Vector2.Transform(origin, matrix);
        var screenBounds = matrix.TransformBox(_sprite.CalculateBounds((ent, sprite), worldPosition, worldRotation, eyeRotation));
        var center = (Vector2i) screenBounds.Center;
        var anchor = new Vector2(MathF.Round(local.X) - center.X, center.Y - MathF.Round(local.Y));
        var up = sprite.NoRotation
            ? sprite.Rotation.RotateVec(Vector2.UnitY)
            : ToScreen((sprite.Rotation + worldRotation).RotateVec(Vector2.UnitY), matrix, pixelsPerMeter);
        var cellSize = Vector2.Abs(sprite.Scale) * pixelsPerMeter / EyeManager.PixelsPerMeter;

        var shader = args.Shader;
        shader.SetParameter("anchor", anchor);
        shader.SetParameter("spriteUp", up);
        shader.SetParameter("cellSize", cellSize);
        shader.SetParameter("cut", RiderCut);
        shader.SetParameter("lift", RiderLift);
    }

    private static Vector2 ToScreen(Vector2 world, Matrix3x2 matrix, float pixelsPerMeter)
    {
        var local = Vector2.TransformNormal(world, matrix) / pixelsPerMeter;
        return new Vector2(local.X, -local.Y);
    }
}