// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._Mini.TypanWar;
using Robust.Client.Graphics;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Mini.TypanWar;

public sealed class SectorDeflectorOverlaySystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly OccluderSystem _occluders = default!;

    [Dependency] private readonly Robust.Client.Audio.AudioSystem _audio = default!;
    [Dependency] private readonly IEyeManager _eyes = default!;

    private readonly Dictionary<NetEntity, (SectorDeflectorHitEvent Field, float Expiry)> _fields = new();
    private readonly List<NetEntity> _expired = new();
    private readonly SoundPathSpecifier _ambient = new("/Audio/_Orion/Machines/Energy/energyshield_ambient.ogg");
    private readonly SoundPathSpecifier _parry = new("/Audio/_Orion/Machines/Energy/energyshield_parry.ogg");
    private EntityUid? _hum;
    private float _clock;
    private float _buzzUntil;
    private MapId _buzzMap;
    private float _buzzGain;

    private static float Proximity(float distance)
    {
        var t = Math.Clamp(1f - distance / 12f, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private Vector2 WorldCenter(SectorDeflectorHitEvent field)
    {
        if (EntityManager.TryGetEntity(field.Grid, out var grid) &&
            TryComp<TransformComponent>(grid, out var xform) && xform.MapID == field.Map)
            return Vector2.Transform(field.Center, _transform.GetWorldMatrix(xform));

        return field.WorldCenter;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _clock += frameTime;
        var eye = _eyes.CurrentEye.Position;
        var volume = 0f;
        _expired.Clear();
        foreach (var (grid, entry) in _fields)
        {
            if (_clock >= entry.Expiry)
            {
                _expired.Add(grid);
                continue;
            }

            var field = entry.Field;
            if (eye.MapId != field.Map)
                continue;

            var distance = MathF.Abs(Vector2.Distance(eye.Position, WorldCenter(field)) - field.Radius);
            volume = MathF.Max(volume, Proximity(distance));
        }

        foreach (var grid in _expired)
            _fields.Remove(grid);

        var buzz = eye.MapId == _buzzMap
            ? _buzzGain * Math.Clamp((_buzzUntil - _clock) / 0.7f, 0f, 1f)
            : 0f;
        if (volume <= 0f && buzz <= 0f)
        {
            if (_hum != null)
                _hum = _audio.Stop(_hum);
            return;
        }

        _hum ??= _audio.PlayGlobal(_ambient, Filter.Local(), true,
            AudioParams.Default.WithLoop(true).WithVolume(-24f))?.Entity;
        if (TryComp<Robust.Shared.Audio.Components.AudioComponent>(_hum, out var audio))
            _audio.SetGain(_hum, volume * 0.22f + buzz, audio);
    }

    private void PlayImpact(SectorDeflectorHitEvent hit)
    {
        var eye = _eyes.CurrentEye.Position;
        if (!hit.Shuttle || hit.Map != eye.MapId || _clock < _buzzUntil)
            return;

        var contact = hit.WorldCenter + new Vector2(MathF.Cos(hit.WorldAngle), MathF.Sin(hit.WorldAngle)) * hit.Radius;
        var distance = Vector2.Distance(eye.Position, contact);
        if (distance >= 32f)
            return;

        _buzzUntil = _clock + 0.7f;
        _buzzMap = hit.Map;
        _buzzGain = 0.75f * (1f - distance / 32f);
        _audio.PlayGlobal(_parry, Filter.Local(), true,
            AudioParams.Default.WithPitchScale(0.78f).WithVolume(3f - distance));
    }

    public override void Initialize()
    {
        base.Initialize();

        var overlay = new SectorDeflectorOverlay(
            this,
            EntityManager,
            _transform,
            _prototypes.Index<ShaderPrototype>("unshaded").Instance())
        {
            ZIndex = ParallaxSystem.ParallaxZIndex + 1,
        };
        _overlays.AddOverlay(overlay);
        SubscribeNetworkEvent<SectorDeflectorFieldEvent>(ev =>
            _fields[ev.Field.Grid] = (ev.Field, _clock + 1.1f));
        SubscribeNetworkEvent<SectorDeflectorHitEvent>(hit =>
        {
            overlay.AddHit(hit);
            PlayImpact(hit);
        });
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<SectorDeflectorOverlay>();
        _hum = _audio.Stop(_hum);
        _fields.Clear();
        base.Shutdown();
    }

    private sealed class SectorDeflectorOverlay(
        SectorDeflectorOverlaySystem system,
        IEntityManager entities,
        SharedTransformSystem transform,
        ShaderInstance shader) : Overlay
    {
        private const float Lifetime = 0.42f;
        private const int Segments = 128;
        private const int MaxColumns = 320;
        private const int MaxRows = 5;
        private readonly DrawVertexUV2DColor[] _rim = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _inner = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _halo = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _lines = new DrawVertexUV2DColor[6 * (MaxColumns + 2) * MaxRows];
        private readonly bool[] _sampleSolid = new bool[Segments + 1];
        private readonly bool[] _sampleVisible = new bool[Segments + 1];
        private readonly float[] _sampleDistance = new float[Segments + 1];
        private readonly float[] _sampleAngle = new float[Segments + 1];
        private readonly float[] _sampleDisp = new float[Segments + 1];
        private readonly float[] _sampleGlow = new float[Segments + 1];
        private readonly List<(SectorDeflectorHitEvent Hit, float Age)> _hits = new();

        // Below grids and entities, so walls and shuttle tiles cover the field; FOV darkens it behind walls.
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

        public void AddHit(SectorDeflectorHitEvent hit) => _hits.Add((hit, 0f));

        protected override void FrameUpdate(FrameEventArgs args)
        {
            for (var i = _hits.Count - 1; i >= 0; i--)
            {
                var (hit, age) = _hits[i];
                age += args.DeltaSeconds;
                if (age >= Duration(hit))
                    _hits.RemoveAt(i);
                else
                    _hits[i] = (hit, age);
            }
        }

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (_hits.Count == 0 && system._fields.Count == 0)
                return;

            var handle = args.WorldHandle;
            handle.UseShader(shader);
            handle.SetTransform(Matrix3x2.Identity);
            var eye = system._eyes.CurrentEye.Position;
            var view = args.WorldAABB;
            foreach (var (field, expiry) in system._fields.Values)
            {
                if (field.Map != args.MapId || eye.MapId != field.Map)
                    continue;

                var center = system.WorldCenter(field);
                var delta = eye.Position - center;
                var opacity = Proximity(MathF.Abs(delta.Length() - field.Radius));
                opacity *= Math.Clamp((expiry - system._clock) / 0.25f, 0f, 1f);
                if (opacity > 0f)
                    DrawArc(handle, field, center, MathF.Atan2(delta.Y, delta.X), opacity, -1f, args.MapId, eye, view);
            }

            foreach (var (hit, age) in _hits)
            {
                if (hit.Map != args.MapId)
                    continue;

                // Project the contact into world space so its cells align with the passive field.
                var center = hit.WorldCenter;
                var angle = hit.WorldAngle;
                if (entities.TryGetEntity(hit.Grid, out var grid) &&
                    entities.TryGetComponent<TransformComponent>(grid, out var xform) && xform.MapID == args.MapId)
                {
                    var matrix = transform.GetWorldMatrix(xform);
                    center = Vector2.Transform(hit.Center, matrix);
                    angle = hit.Angle + MathF.Atan2(matrix.M12, matrix.M11);
                }

                DrawArc(handle, hit, center, angle, 1f, age / Duration(hit), args.MapId, eye, view);
            }

            handle.UseShader(null);
        }

        private static float Duration(SectorDeflectorHitEvent hit) => hit.Shuttle ? 1.15f : Lifetime;

        private static Color ShieldColor(SectorDeflectorHitEvent field) =>
            Color.FromSrgb(field.Typan ? new Color(1f, 0.24f, 0.17f)
                : field.Outpost ? new Color(0.26f, 1f, 0.56f) : new Color(0.18f, 0.74f, 1f));

        private static bool ArcTouchesView(Vector2 center, float radius, float depth, in Box2 view)
        {
            var closest = Vector2.Clamp(center, view.BottomLeft, view.TopRight);
            var outer = radius + 2f;
            if (Vector2.DistanceSquared(closest, center) > outer * outer)
                return false;

            var far = MathF.Max(
                MathF.Max(Vector2.DistanceSquared(view.BottomLeft, center), Vector2.DistanceSquared(view.BottomRight, center)),
                MathF.Max(Vector2.DistanceSquared(view.TopLeft, center), Vector2.DistanceSquared(view.TopRight, center)));
            var inner = MathF.Max(0f, radius - depth - 2f);
            return far >= inner * inner;
        }

        private void DrawArc(DrawingHandleWorld handle, SectorDeflectorHitEvent field,
            Vector2 center, float angle, float opacity, float progress, MapId mapId, MapCoordinates eye, in Box2 view)
        {
            var radius = field.Radius;
            if (radius <= 0f)
                return;

            var impact = progress >= 0f;
            var extent = impact
                ? MathF.Min(MathF.PI, SectorDeflectorHitEvent.BaseTotalHalfAngle * field.ArcScale)
                : MathF.Min(MathF.PI, 24f / radius);
            if (extent <= 0f)
                return;

            var tint = ShieldColor(field);
            var fade = impact ? 1f - progress : opacity;
            if (fade <= 0f)
                return;
            var wave = impact ? 1f - fade * fade : 0f;
            var rows = impact ? (field.Shuttle ? MaxRows : 3) : 2;
            var pitch = MathF.Min(0.85f, radius / (MaxRows + 1));
            var depth = pitch * rows;
            var halfLength = radius * extent;
            var segments = Math.Clamp((int) MathF.Ceiling(halfLength * 3f), 24, Segments);

            if (!ArcTouchesView(center, radius, depth, view))
                return;

            var startAngle = angle - extent;
            var sampleStep = 2f * extent / segments;
            var arcStep = radius * sampleStep;
            var sampleCount = segments + 1;

            // Sample the arc: grid tiles are contacts (the shield enters the wall) and occluders hide parts behind walls.
            for (var i = 0; i < sampleCount; i++)
            {
                var theta = startAngle + sampleStep * i;
                var normal = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                var edge = center + normal * radius;
                var solid = system._maps.TryFindGridAt(mapId, edge, out _, out _);
                if (!solid)
                {
                    var inner = center + normal * (radius - depth);
                    solid = system._maps.TryFindGridAt(mapId, inner, out _, out _);
                    _sampleVisible[i] = system._occluders.InRangeUnoccluded(
                        eye, new MapCoordinates(edge, mapId), 0f, ignoreTouching: false);
                }
                else
                {
                    // Hidden under the grid, so keep the run continuous for a pixel-tight clip.
                    _sampleVisible[i] = true;
                }
                _sampleSolid[i] = solid;
            }

            SectorDeflectorArcGeometry.FindContactSamples(_sampleSolid.AsSpan(0, sampleCount), startAngle, sampleStep, arcStep,
                _sampleDistance.AsSpan(0, sampleCount), _sampleAngle.AsSpan(0, sampleCount));

            for (var i = 0; i < sampleCount; i++)
            {
                _sampleDisp[i] = 0f;
                _sampleGlow[i] = 1f;
                if (_sampleSolid[i] || !_sampleVisible[i])
                    continue;

                var distance = _sampleDistance[i];
                var envelope = SectorDeflectorArcGeometry.ContactEnvelope(distance);
                if (envelope <= 0f)
                    continue;

                var phase = system._clock * SectorDeflectorArcGeometry.ContactSpeed -
                    distance * SectorDeflectorArcGeometry.ContactWaveNumber + _sampleAngle[i];
                _sampleDisp[i] = envelope * SectorDeflectorArcGeometry.ContactDisplacement * MathF.Sin(phase);
                _sampleGlow[i] = 1f + envelope * SectorDeflectorArcGeometry.ContactGlow * MathF.Cos(phase);
            }

            var white = Texture.White;
            var runStart = 0;
            while (runStart < sampleCount)
            {
                while (runStart < sampleCount && !_sampleVisible[runStart])
                    runStart++;
                if (runStart >= sampleCount)
                    break;

                var runEnd = runStart;
                while (runEnd + 1 < sampleCount && _sampleVisible[runEnd + 1])
                    runEnd++;

                var count = 2 * (runEnd - runStart + 1);
                var vertexIndex = 0;
                for (var i = runStart; i <= runEnd; i++)
                {
                    var t = 2f * i / segments - 1f;
                    var theta = startAngle + sampleStep * i;
                    var normal = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                    var edge = center + normal * (radius + _sampleDisp[i]);
                    var pulse = Strength(t, wave, impact);
                    var glow = _sampleGlow[i];
                    var alpha = Math.Clamp(fade * pulse * glow, 0f, 1f);
                    var core = Color.InterpolateBetween(tint, Color.White,
                        impact ? 0.75f * pulse : 0.13f + 0.1f * MathF.Max(0f, glow - 1f));
                    var j = 2 * vertexIndex;
                    _inner[j] = Vertex(edge - normal * depth, tint, 0f);
                    _inner[j + 1] = Vertex(edge - normal * 0.06f, tint, alpha * 0.48f);
                    _rim[j] = Vertex(edge - normal * 0.06f, core, alpha);
                    _rim[j + 1] = Vertex(edge + normal * 0.04f, core, alpha);
                    _halo[j] = Vertex(edge + normal * 0.04f, tint, alpha * 0.55f);
                    _halo[j + 1] = Vertex(edge + normal * 0.42f, tint, 0f);
                    vertexIndex++;
                }

                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _inner.AsSpan(0, count));
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _rim.AsSpan(0, count));
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _halo.AsSpan(0, count));

                runStart = runEnd + 1;
            }

            // Grid lines follow the same samples, so contact oscillation bends them with the rim.
            var columns = Math.Clamp((int) MathF.Round(MathF.Tau * radius / 1.1f), 12, MaxColumns);
            var step = MathF.Tau / columns;
            var first = (int) MathF.Floor((angle - extent) / step);
            var last = (int) MathF.Ceiling((angle + extent) / step);
            var used = 0;
            for (var col = first; col < last; col++)
            {
                for (var row = 0; row < rows; row++)
                {
                    var left = (col + 0.5f * (row % 2)) * step;
                    var mid = left + step * 0.5f;
                    var right = left + step;
                    var inset = row * pitch;
                    var hasA = TryGridVertex(left, inset + pitch / 3f, out var a);
                    var hasB = TryGridVertex(mid, inset, out var b);
                    var hasC = TryGridVertex(right, inset + pitch / 3f, out var c);
                    var hasD = TryGridVertex(left, inset + pitch, out var d);
                    if (hasA && hasB)
                    {
                        _lines[used++] = a;
                        _lines[used++] = b;
                    }
                    if (hasB && hasC)
                    {
                        _lines[used++] = b;
                        _lines[used++] = c;
                    }
                    if (hasA && hasD)
                    {
                        _lines[used++] = a;
                        _lines[used++] = d;
                    }
                }
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, white, _lines.AsSpan(0, used));

            bool TryGridVertex(float theta, float inset, out DrawVertexUV2DColor vertex)
            {
                vertex = default;
                var f = (theta - startAngle) / sampleStep;
                if (f < -0.0001f || f > segments + 0.0001f)
                    return false;

                var clamped = Math.Clamp(f, 0f, segments);
                var index = Math.Min((int) MathF.Floor(clamped), segments - 1);
                if (!_sampleVisible[index] || !_sampleVisible[index + 1])
                    return false;

                var frac = clamped - index;
                var disp = _sampleDisp[index] + (_sampleDisp[index + 1] - _sampleDisp[index]) * frac;
                var glow = _sampleGlow[index] + (_sampleGlow[index + 1] - _sampleGlow[index]) * frac;
                var t = (theta - angle) / extent;
                var alpha = Math.Clamp(fade * Strength(t, wave, impact) * (1f - inset / depth) * 0.85f * glow, 0f, 1f);
                if (alpha <= 0.001f)
                    return false;

                var direction = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                vertex = Vertex(center + direction * (radius - inset + disp), tint, alpha);
                return true;
            }
        }

        private static DrawVertexUV2DColor Vertex(Vector2 point, Color tint, float alpha) =>
            new(point, Vector2.Zero, tint.WithAlpha(Math.Clamp(alpha, 0f, 1f)));

        private static float Strength(float t, float wave, bool impact)
        {
            var envelope = MathF.Max(0f, 1f - t * t);
            if (!impact)
                return 0.52f * envelope;

            var distance = (MathF.Abs(t) - wave) * 7f;
            return envelope * (0.3f + 0.7f / (1f + distance * distance));
        }
    }
}
