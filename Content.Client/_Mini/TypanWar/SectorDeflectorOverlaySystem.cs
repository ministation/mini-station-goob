// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Audio;
using Robust.Shared.Player;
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

        var rsi = _resources.GetResource<RSIResource>(ShieldRsi).RSI;
        if (!rsi.TryGetState("medium", out var state))
        {
            Log.Error($"Sector deflector: sprite state medium is missing in {ShieldRsi}.");
            return;
        }

        var overlay = new SectorDeflectorOverlay(
            this,
            EntityManager,
            _transform,
            _prototypes.Index<ShaderPrototype>("unshaded").Instance(),
            state);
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
                if (age >= (hit.Shuttle ? 1.15f : Lifetime))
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
            foreach (var (field, _) in system._fields.Values)
            {
                if (field.Map != args.MapId || eye.MapId != field.Map)
                    continue;

                var center = system.WorldCenter(field);
                var delta = eye.Position - center;
                var opacity = Proximity(MathF.Abs(delta.Length() - field.Radius));
                if (opacity > 0f)
                    DrawRim(handle, field, center, MathF.Atan2(delta.Y, delta.X), opacity, -1f);
            }

            foreach (var (hit, age) in _hits)
            {
                if (hit.Map != args.MapId)
                    continue;

                var matrix = Matrix3x2.CreateTranslation(-hit.Center)
                    * Matrix3x2.CreateRotation(hit.WorldAngle - hit.Angle)
                    * Matrix3x2.CreateTranslation(hit.WorldCenter);
                if (entities.TryGetEntity(hit.Grid, out var grid) &&
                    entities.TryGetComponent<TransformComponent>(grid, out var xform) && xform.MapID == args.MapId)
                    matrix = transform.GetWorldMatrix(xform);

                handle.SetTransform(matrix);
                DrawShieldPiece(handle, hit, age);
                if (hit.Shuttle)
                    DrawRim(handle, hit, hit.Center, hit.Angle, 1f, age / 1.15f);
            }
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(null);
        }

        private void DrawRim(DrawingHandleWorld handle, SectorDeflectorHitEvent field,
            Vector2 center, float angle, float opacity, float progress)
        {
            var impact = progress >= 0f;
            var tint = field.Typan ? new Color(1f, 0.23f, 0.19f)
                : field.Outpost ? new Color(0.3f, 1f, 0.55f) : new Color(0.3f, 0.8f, 1f);
            var extent = MathF.Min(MathF.PI, 24f / field.Radius);
            var previous = Vector2.Zero;
            for (var i = 0; i <= Segments; i++)
            {
                var t = 2f * i / Segments - 1f;
                var theta = angle + extent * t;
                var normal = new Vector2(MathF.Cos(theta), MathF.Sin(theta));
                if (i > 0)
                {
                    var wave = MathF.Abs(MathF.Abs(t) - progress);
                    var intensity = impact
                        ? (1f - progress) * MathF.Max(0f, 1f - wave * 7f)
                        : 0.48f + 0.08f * MathF.Sin(6f * theta + system._clock * 2f);
                    var alpha = opacity * intensity * (1f - t * t);
                    if (alpha > 0.001f)
                    {
                        // Closely spaced contours at the limb, wider and dimmer toward the interior.
                        for (var j = 0; j < 9; j++)
                        {
                            var radius = field.Radius - j * j * 0.035f;
                            var color = tint.WithAlpha(alpha * (1f - j / 9f));
                            handle.DrawLine(center + previous * radius, center + normal * radius, color);
                        }
                        if (impact)
                            handle.DrawLine(center + previous * field.Radius, center + normal * field.Radius,
                                Color.White.WithAlpha(alpha));
                    }
                }

                previous = normal;
            }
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

            var progress = age / (hit.Shuttle ? 1.15f : Lifetime);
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
