// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Parallax;
using Content.Shared._Mini.TypanWar;
using Robust.Client.GameObjects;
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

    [Dependency] private readonly Robust.Client.Audio.AudioSystem _audio = default!;
    [Dependency] private readonly MapSystem _maps = default!;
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
    private float _nextImpactSound;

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
        if (hit.Broken || hit.Map != eye.MapId)
            return;

        var contact = WorldCenter(hit) + new Vector2(MathF.Cos(hit.WorldAngle), MathF.Sin(hit.WorldAngle)) * hit.Radius;
        var distance = Vector2.Distance(eye.Position, contact);

        if (hit.Shuttle)
        {
            if (distance >= 32f || _clock < _buzzUntil)
                return;

            _buzzUntil = _clock + 0.7f;
            _buzzMap = hit.Map;
            _buzzGain = 0.75f * (1f - distance / 32f);
            _audio.PlayGlobal(_parry, Filter.Local(), true,
                AudioParams.Default.WithPitchScale(0.78f).WithVolume(3f - distance));
            return;
        }

        // Projectile interceptions had no impact sound at all; keep bursts dense but rate-limited.
        if (distance >= 40f || _clock < _nextImpactSound)
            return;

        _nextImpactSound = _clock + 0.08f;
        var volume = Math.Clamp(1f - distance * 0.45f, -16f, 1f);
        _audio.PlayGlobal(_parry, Filter.Local(), true,
            AudioParams.Default.WithPitchScale(1.15f).WithVariation(0.15f).WithVolume(volume));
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
            if (hit.Broken)
                _fields.Remove(hit.Grid);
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
        private const float Lifetime = 0.55f;
        private readonly List<(NetEntity Grid, float Angle)> _contacts = new();
        private float _nextContact;
        private const int Segments = 128;
        private const int MaxColumns = 320;
        private const int MaxRows = 5;
        private readonly DrawVertexUV2DColor[] _rim = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _inner = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _halo = new DrawVertexUV2DColor[2 * (Segments + 1)];
        private readonly DrawVertexUV2DColor[] _lines = new DrawVertexUV2DColor[6 * (MaxColumns + 2) * MaxRows];
        private readonly List<(SectorDeflectorHitEvent Hit, float Age)> _hits = new();

        // Below grids and entities: walls, floors and props cover the field, and the engine's hard FOV
        // (ApplyFovToBuffer, applied to the final frame) blacks out the part behind walls.
        // No manual per-sample LOS clipping: it cut whole band columns at sample resolution and looked ragged.
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowWorld;

        public void AddHit(SectorDeflectorHitEvent hit)
        {
            if (hit.Broken)
                _hits.RemoveAll(entry => entry.Hit.Grid == hit.Grid);
            _hits.Add((hit, 0f));
        }

        protected override void FrameUpdate(FrameEventArgs args)
        {
            if (system._clock >= _nextContact)
            {
                _nextContact = system._clock + 0.08f;
                _contacts.Clear();
                var eye = system._eyes.CurrentEye.Position;
                foreach (var (field, _) in system._fields.Values)
                {
                    if (field.Map != eye.MapId || field.Radius <= 0f)
                        continue;

                    var center = system.WorldCenter(field);
                    var delta = eye.Position - center;
                    if (MathF.Abs(delta.Length() - field.Radius) >= 12f)
                        continue;

                    // Trace only the visible band. Floors hide the field, so light its entry and exit.
                    var angle = MathF.Atan2(delta.Y, delta.X);
                    var length = MathF.Min(24f, MathF.PI * field.Radius);
                    var inside = false;
                    for (var s = -length; s <= length; s += 0.5f)
                    {
                        var theta = angle + s / field.Radius;
                        var point = center + new Vector2(MathF.Cos(theta), MathF.Sin(theta)) * field.Radius;
                        var occupied = system._maps.TryFindGridAt(field.Map, point, out var grid, out _) &&
                            entities.GetNetEntity(grid) != field.Grid;
                        if (occupied != inside && s > -length)
                            _contacts.Add((field.Grid, theta - 0.25f / field.Radius));
                        inside = occupied;
                    }
                }
            }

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
                    DrawArc(handle, field, center, MathF.Atan2(delta.Y, delta.X), opacity, -1f, view);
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

                DrawArc(handle, hit, center, angle, 1f, age / Duration(hit), view);
            }

            handle.UseShader(null);
        }

        private static float Duration(SectorDeflectorHitEvent hit) => hit.Broken ? 0.9f : hit.Shuttle ? 1.15f : Lifetime;

        private static Color ShieldColor(SectorDeflectorHitEvent field) =>
            SectorDeflectorHitEvent.GetShieldColor(field.Typan, field.Outpost, field.Pirate);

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
            Vector2 center, float angle, float opacity, float progress, in Box2 view)
        {
            var radius = field.Radius;
            if (radius <= 0f)
                return;

            var impact = progress >= 0f;
            var extent = field.Broken ? MathF.PI : impact
                ? MathF.Min(MathF.PI, SectorDeflectorHitEvent.BaseTotalHalfAngle * field.ArcScale)
                : MathF.Min(MathF.PI, 24f / radius);
            if (extent <= 0f)
                return;

            var tint = ShieldColor(field);
            var fade = impact ? 1f - progress : opacity;
            if (fade <= 0f)
                return;
            var wave = impact ? 1f - fade * fade : 0f;
            var rows = impact ? (field.Shuttle || field.Broken ? MaxRows : 3) : 2;
            var pitch = impact && !field.Shuttle && !field.Broken
                ? 0.35f
                : MathF.Min(0.85f, radius / (MaxRows + 1));
            var depth = pitch * rows;
            var halfLength = radius * extent;
            var segments = Math.Clamp((int) MathF.Ceiling(halfLength * 3f), 24, Segments);

            if (!ArcTouchesView(center, radius, depth, view))
                return;

            // Three connected bands: diffuse inner field, bright contact edge and outer halo.
            for (var i = 0; i <= segments; i++)
            {
                var t = 2f * i / segments - 1f;
                var theta = angle + extent * t;
                var normal = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                var edge = center + normal * (radius + (field.Broken ? wave * 0.65f : 0f));
                var pulse = Pulse(theta, 0f);
                var alpha = fade * pulse;
                var core = Color.InterpolateBetween(tint, Color.White, impact ? 0.75f * pulse : 0.13f);
                var j = 2 * i;
                _inner[j] = Vertex(edge - normal * depth, tint, 0f);
                _inner[j + 1] = Vertex(edge - normal * 0.06f, tint, alpha * 0.48f);
                _rim[j] = Vertex(edge - normal * 0.06f, core, alpha);
                _rim[j + 1] = Vertex(edge + normal * 0.04f, core, alpha);
                _halo[j] = Vertex(edge + normal * 0.04f, tint, alpha * 0.55f);
                _halo[j + 1] = Vertex(edge + normal * 0.42f, tint, 0f);
            }

            var count = 2 * (segments + 1);
            var white = Texture.White;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _inner.AsSpan(0, count));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _rim.AsSpan(0, count));
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, white, _halo.AsSpan(0, count));

            // Anchor columns to the circumference, so walking along the field doesn't drag the grid.
            var columns = Math.Clamp((int) MathF.Round(MathF.Tau * radius / 1.1f), 12, MaxColumns);
            var step = MathF.Tau / columns;
            var first = (int) MathF.Floor((angle - extent) / step);
            var last = (int) MathF.Ceiling((angle + extent) / step);
            var used = 0;
            for (var col = first; col < last; col++)
            {
                for (var row = 0; row < rows; row++)
                {
                    // Each cell contributes two slanted edges and one vertical edge.
                    var left = (col + 0.5f * (row % 2)) * step;
                    var mid = left + step * 0.5f;
                    var inset = row * pitch;
                    var a = GridVertex(left, inset + pitch / 3f);
                    var b = GridVertex(mid, inset);
                    var c = GridVertex(left + step, inset + pitch / 3f);
                    var d = GridVertex(left, inset + pitch);
                    _lines[used++] = a;
                    _lines[used++] = b;
                    _lines[used++] = b;
                    _lines[used++] = c;
                    _lines[used++] = a;
                    _lines[used++] = d;
                }
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, white, _lines.AsSpan(0, used));

            if (impact)
                DrawBurst(handle, center, radius, angle, tint, progress, field.Broken);

            float Pulse(float theta, float inset)
            {
                var t = (theta - angle) / extent;
                if (field.Broken)
                {
                    var fracture = 0.5f + 0.25f * (MathF.Sin(theta * 41f) + MathF.Sin(theta * 17f + inset));
                    return Math.Clamp(1.3f + fracture - 2.5f * progress, 0f, 1f);
                }

                var envelope = MathF.Max(0f, 1f - t * t);
                if (impact)
                {
                    var distance = (MathF.Sqrt(t * t + inset * inset / (depth * depth)) - wave) * 6f;
                    return envelope * (0.22f + 0.78f / (1f + distance * distance));
                }

                var glow = 0f;
                foreach (var (grid, contact) in _contacts)
                {
                    if (grid != field.Grid)
                        continue;
                    var distance = MathF.Abs(MathF.IEEERemainder(theta - contact, MathF.Tau)) * radius;
                    var ripple = MathF.Cos(distance * 5f + inset * 3f - system._clock * 9f);
                    glow = MathF.Max(glow, (0.65f + 0.25f * ripple) / (1f + distance * distance));
                }
                return (0.45f + glow) * envelope;
            }

            DrawVertexUV2DColor GridVertex(float theta, float inset)
            {
                var alpha = fade * Pulse(theta, inset) * (1f - inset / depth);
                var direction = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                var drift = field.Broken ? wave * (0.6f + MathF.Sin(37f * theta + inset)) : 0f;
                return Vertex(center + direction * (radius - inset + drift), tint, alpha * 0.85f);
            }
        }

        private static DrawVertexUV2DColor Vertex(Vector2 point, Color tint, float alpha) =>
            new(point, Vector2.Zero, tint.WithAlpha(Math.Clamp(alpha, 0f, 1f)));

        private void DrawBurst(DrawingHandleWorld handle, Vector2 center, float radius, float angle,
            Color tint, float progress, bool broken)
        {
            var normal = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            var origin = center + normal * radius;
            var flash = MathF.Max(0f, 1f - progress * 3.5f);
            var color = broken ? new Color(1f, 0.48f, 0.12f) : tint;
            var size = broken ? 2.4f : 1.15f;
            var used = 0;
            if (flash > 0f)
            {
                // Two radial gradients: a short white core and a broader colored bloom.
                for (var layer = 0; layer < 2; layer++)
                {
                    var reach = size * (layer == 0 ? 1f : 0.34f) * (1.4f - flash * 0.6f);
                    var previous = origin + Vector2.UnitX * reach;
                    for (var i = 1; i <= 24; i++)
                    {
                        var a = i * MathF.Tau / 24f;
                        var next = origin + new Vector2(MathF.Cos(a), MathF.Sin(a)) * reach;
                        _lines[used++] = Vertex(origin, Color.White, flash);
                        _lines[used++] = Vertex(previous, color, 0f);
                        _lines[used++] = Vertex(next, color, 0f);
                        previous = next;
                    }
                }
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, Texture.White, _lines.AsSpan(0, used));
                used = 0;
                var streak = Vector2.UnitX * size * 4f * flash;
                _lines[used++] = Vertex(origin - streak, color, 0f);
                _lines[used++] = Vertex(origin, Color.White, flash);
                _lines[used++] = Vertex(origin, Color.White, flash);
                _lines[used++] = Vertex(origin + streak, color, 0f);
            }

            var fade = 1f - progress;
            var count = broken ? 36 : 18;
            for (var i = 0; i < count; i++)
            {
                var a = angle + i * 2.4f;
                var direction = new Vector2(MathF.Cos(a), MathF.Sin(a));
                if (!broken)
                    direction += normal * 0.62f;
                var speed = size * (1.3f + 0.6f * MathF.Sin(i * 43f));
                var tip = origin + direction * speed * (1.15f - fade * fade);
                _lines[used++] = Vertex(tip, Color.White, fade * fade);
                _lines[used++] = Vertex(tip - direction * speed * fade * 0.35f, color, 0f);
            }
            handle.DrawPrimitives(DrawPrimitiveTopology.LineList, Texture.White, _lines.AsSpan(0, used));
        }
    }
}
