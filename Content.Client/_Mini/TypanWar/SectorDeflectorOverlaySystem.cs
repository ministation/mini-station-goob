// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Mini.TypanWar;

public sealed class SectorDeflectorOverlaySystem : EntitySystem
{
    private static readonly ResPath ShieldRsi = new("/Textures/_Orion/Effects/EnergyDome/energydome_medium.rsi");

    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IResourceCache _resources = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        var rsi = _resources.GetResource<RSIResource>(ShieldRsi).RSI;
        if (!rsi.TryGetState("medium", out var state))
        {
            Log.Error($"Sector deflector: sprite state medium is missing in {ShieldRsi}.");
            return;
        }

        var overlay = new SectorDeflectorOverlay(
            EntityManager,
            _transform,
            _prototypes.Index<ShaderPrototype>("unshaded").Instance(),
            state);
        _overlays.AddOverlay(overlay);
        SubscribeNetworkEvent<SectorDeflectorHitEvent>(overlay.AddHit);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<SectorDeflectorOverlay>();
        base.Shutdown();
    }

    private sealed class SectorDeflectorOverlay(
        IEntityManager entities,
        SharedTransformSystem transform,
        ShaderInstance shader,
        RSI.State shieldState) : Overlay
    {
        private const float Lifetime = 0.42f;
        private const int Segments = 64;
        private const float InnerRadiusFactor = 0.68f;
        private const float OuterRadiusFactor = 0.995f;
        private readonly List<(SectorDeflectorHitEvent Hit, float Age)> _hits = new();

        public override OverlaySpace Space => OverlaySpace.WorldSpace;

        public void AddHit(SectorDeflectorHitEvent hit) => _hits.Add((hit, 0f));

        protected override void FrameUpdate(FrameEventArgs args)
        {
            for (var i = _hits.Count - 1; i >= 0; i--)
            {
                var (hit, age) = _hits[i];
                age += args.DeltaSeconds;
                if (age >= Lifetime)
                    _hits.RemoveAt(i);
                else
                    _hits[i] = (hit, age);
            }
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (_hits.Count == 0)
                return;

            var handle = args.WorldHandle;
            handle.UseShader(shader);
            foreach (var (hit, age) in _hits)
            {
                if (!entities.TryGetEntity(hit.Grid, out var grid) ||
                    !entities.TryGetComponent<TransformComponent>(grid, out var xform) || xform.MapID != args.MapId)
                    continue;

                handle.SetTransform(transform.GetWorldMatrix(xform));
                DrawShieldPiece(handle, hit, age);
            }
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(null);
        }

        private void DrawShieldPiece(DrawingHandleWorld handle, SectorDeflectorHitEvent hit, float age)
        {
            var frame = GetFrame(age);
            if (frame is not AtlasTexture atlas)
                return;

            var source = atlas.SourceTexture;
            var width = source.Width;
            var height = source.Height;
            var sub = atlas.SubRegion;
            // AtlasTexture.NormalizedSubRegion in Robust uses this exact mapping.
            var uvLeft = sub.Left / width;
            var uvRight = sub.Right / width;
            var uvBottom = (height - sub.Bottom) / height;
            var uvTop = (height - sub.Top) / height;

            var progress = age / Lifetime;
            var fade = 1f - progress;
            // A giant curved piece of the Turtle dome sprite along the hit edge of the shield circle.
            var scale = MathF.Max(0.01f, hit.ArcScale);
            var halfAngle = SectorDeflectorHitEvent.BaseHalfAngle * scale;
            var featherAngle = SectorDeflectorHitEvent.BaseFeatherAngle * scale;
            var tint = Color.FromSrgb(hit.Typan
                ? new Color(1f, 0.08f, 0.06f)
                : hit.Outpost
                    ? new Color(0.15f, 0.9f, 0.35f)
                    : new Color(0.1f, 0.55f, 1f));
            var totalHalfAngle = halfAngle + featherAngle;
            // Client assemblies are IL-verified and reject stackalloc, so use a small array per hit.
            var strip = new DrawVertexUV2DColor[2 * (Segments + 1)];

            for (var i = 0; i <= Segments; i++)
            {
                var offset = -totalHalfAngle + 2f * totalHalfAngle * i / Segments;
                var direction = new Vector2(MathF.Cos(hit.Angle + offset), MathF.Sin(hit.Angle + offset));
                // The main piece stays untouched; only extra fading sprites are drawn past both arc ends.
                var distance = MathF.Abs(offset);
                var angularFade = 1f;
                if (distance > halfAngle)
                {
                    var edge = Math.Clamp((halfAngle + featherAngle - distance) / featherAngle, 0f, 1f);
                    angularFade = edge * edge * (3f - 2f * edge);
                }
                var color = tint.WithAlpha(fade * angularFade);
                var inner = hit.Center + direction * (hit.Radius * InnerRadiusFactor);
                var outer = hit.Center + direction * (hit.Radius * OuterRadiusFactor);
                strip[2 * i] = new DrawVertexUV2DColor(inner, ToUv(inner, hit, uvLeft, uvRight, uvBottom, uvTop), color);
                strip[2 * i + 1] = new DrawVertexUV2DColor(outer, ToUv(outer, hit, uvLeft, uvRight, uvBottom, uvTop), color);
            }

            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, source, strip);
        }

        private Texture GetFrame(float age)
        {
            var frames = shieldState.GetFrames(RsiDirection.South);
            var time = age % shieldState.AnimationLength;
            var index = 0;
            while (index < shieldState.Delays.Length - 1 && time >= shieldState.Delays[index])
            {
                time -= shieldState.Delays[index];
                index++;
            }

            return frames[Math.Min(index, frames.Length - 1)];
        }

        private static Vector2 ToUv(Vector2 local, SectorDeflectorHitEvent hit, float left, float right, float bottom, float top)
        {
            // The whole dome texture maps onto the station-sized shield circle. Only the hit sector is drawn.
            var u = 0.5f + (local.X - hit.Center.X) / (2f * hit.Radius);
            var v = 0.5f + (local.Y - hit.Center.Y) / (2f * hit.Radius);
            return new Vector2(left + u * (right - left), bottom + v * (top - bottom));
        }
    }
}
