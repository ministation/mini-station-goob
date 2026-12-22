// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Mini.TypanWar;

public sealed class SectorDeflectorOverlaySystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        var overlay = new SectorDeflectorOverlay(EntityManager, _transform, _prototypes.Index<ShaderPrototype>("unshaded").Instance());
        _overlays.AddOverlay(overlay);
        SubscribeNetworkEvent<SectorDeflectorHitEvent>(overlay.AddHit);
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<SectorDeflectorOverlay>();
        base.Shutdown();
    }

    private sealed class SectorDeflectorOverlay(IEntityManager entities, SharedTransformSystem transform, ShaderInstance shader) : Overlay
    {
        private const float Lifetime = 0.42f;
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
                DrawArc(handle, hit, age / Lifetime);
            }
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(null);
        }

        private static void DrawArc(DrawingHandleWorld handle, SectorDeflectorHitEvent hit, float progress)
        {
            const int segments = 32;
            // Keep the flash local to the impact even on the largest stations.
            var halfAngle = MathF.Min(0.7f, (7f + 10f * progress) / hit.Radius);
            var tint = hit.Typan ? new Color(1f, 0.035f, 0.035f) : new Color(0.07f, 0.47f, 1f);
            var rim = hit.Typan ? new Color(1f, 0.38f, 0.32f) : new Color(0.46f, 0.85f, 1f);
            Span<DrawVertexUV2DColor> strip = stackalloc DrawVertexUV2DColor[2 * (segments + 1)];
            // Feather both sides of the bright rim, with a deeper wash towards the station.
            ReadOnlySpan<(float Offset, Color Color)> bands =
            [
                (-2.8f, tint.WithAlpha(0f)),
                (-0.36f, tint.WithAlpha(0.29f)),
                (-0.06f, tint.WithAlpha(0.65f)),
                (0f, rim),
                (0.08f, tint.WithAlpha(0.42f)),
                (0.48f, tint.WithAlpha(0f)),
            ];
            for (var band = 1; band < bands.Length; band++)
            {
                var (inner, a) = bands[band - 1];
                var (outer, b) = bands[band];
                for (var i = 0; i <= segments; i++)
                {
                    var t = 2f * i / segments - 1f;
                    var fade = (1f - t * t) * (1f - progress);
                    var angle = hit.Angle + halfAngle * t;
                    var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    strip[2 * i] = new(hit.Center + direction * (hit.Radius + inner), a.WithAlpha(a.A * fade));
                    strip[2 * i + 1] = new(hit.Center + direction * (hit.Radius + outer), b.WithAlpha(b.A * fade));
                }
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, Texture.White, strip);
            }
        }
    }
}
