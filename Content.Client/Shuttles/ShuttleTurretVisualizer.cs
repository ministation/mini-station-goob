// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client.Shuttles;

public sealed class ShuttleTurretVisualizer : VisualizerSystem<ShuttleTurretComponent>
{
    private const float MaxRecoveryTime = 0.32f;
    private static readonly string[] FlashLayers = ["muzzle", "muzzle2", "muzzle3", "muzzle4"];
    private readonly Dictionary<EntityUid, float> _shots = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<ShuttleWeaponFiredEvent>(args => _shots[GetEntity(args.Gun)] = 0f);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        foreach (var (uid, elapsed) in _shots)
        {
            if (!TryComp<GunComponent>(uid, out var gun) || !TryComp<SpriteComponent>(uid, out var sprite) ||
                !SpriteSystem.TryGetLayer((uid, sprite), "barrel", out var barrel, false) ||
                barrel.ActualRsi is not { } rsi)
            {
                _shots.Remove(uid);
                continue;
            }

            var duration = MathF.Min(MaxRecoveryTime, 0.85f / gun.FireRate);
            if (elapsed >= duration)
                _shots.Remove(uid);
            else
                _shots[uid] = elapsed + frameTime;

            // Layer offsets are in sprite space. The railgun faces east before sprite rotation.
            var angle = barrel.Rotation - sprite.Rotation - Math.PI / 2;
            var length = Math.Max(rsi.Size.X, rsi.Size.Y) / 2f;
            var strength = duration / MaxRecoveryTime;
            var recovery = MathF.Max(0f, 1f - elapsed / duration);
            var recoil = (length / 8f + 2f * strength) * recovery * recovery;
            SpriteSystem.LayerSetOffset(barrel, -angle.ToVec() * (recoil / EyeManager.PixelsPerMeter));

            if (SpriteSystem.TryGetLayer((uid, sprite), "muzzle", out var flash, false))
                UpdateFlashes((uid, sprite), barrel.State.Name, flash, angle, length - recoil, strength, elapsed);
            else if (SpriteSystem.TryGetLayer((uid, sprite), "harpoon-bolt", out var bolt, false))
            {
                var travel = elapsed / 0.16f;
                SpriteSystem.LayerSetVisible(bolt, travel < 1f);
                if (travel >= 1f)
                    continue;

                SpriteSystem.LayerSetRotation(bolt, barrel.Rotation);
                SpriteSystem.LayerSetOffset(bolt, angle.ToVec() * (1.5f * travel));
                SpriteSystem.LayerSetColor(bolt, Color.White.WithAlpha(MathF.Min(1f, 2f * (1f - travel))));
            }
        }
    }

    private void UpdateFlashes(Entity<SpriteComponent?> sprite, string? state, SpriteComponent.Layer template,
        Angle angle, float length, float strength, float elapsed)
    {
        // Lateral pixel offsets from the pivot for each visible muzzle, not the number of projectiles.
        ReadOnlySpan<float> offsets = state switch
        {
            "machinegun-2" => [-4, 4],
            "laser-2" => [-4.5f, 4.5f],
            "autocannon-3" => [-5, 5],
            "grenade-3" => [-5.5f, 5.5f],
            "rocket" => [-6, 6],
            "rocket-2" => [-8, 0, 8],
            "rocket-3" => [-10.5f, -3.5f, 3.5f, 10.5f],
            _ => [0],
        };

        var alpha = 1f - elapsed / (0.06f + 0.08f * strength);
        var scale = (0.45f + 0.5f * strength) * (0.6f + 0.4f * alpha);
        // Keep adjacent flashes distinct on closely spaced launch rails.
        var width = offsets.Length == 1 ? scale : MathF.Min(scale, (offsets[1] - offsets[0]) / 22f);
        for (var i = 0; i < FlashLayers.Length; i++)
        {
            var visible = alpha > 0f && i < offsets.Length;
            if (!SpriteSystem.LayerMapTryGet(sprite, FlashLayers[i], out var layer, false))
            {
                if (!visible)
                    break;

                layer = SpriteSystem.AddLayer(sprite, template.ToPrototypeData(), null);
                SpriteSystem.LayerMapSet(sprite, FlashLayers[i], layer);
            }

            SpriteSystem.LayerSetVisible(sprite, layer, visible);
            if (!visible)
                continue;

            var offset = new Vector2(length + 7f * scale, offsets[i]);
            SpriteSystem.LayerSetRotation(sprite, layer, angle);
            SpriteSystem.LayerSetOffset(sprite, layer, angle.RotateVec(offset) / EyeManager.PixelsPerMeter);
            SpriteSystem.LayerSetScale(sprite, layer, new Vector2(scale, width));
            SpriteSystem.LayerSetColor(sprite, layer, Color.White.WithAlpha(alpha));
        }
    }

    protected override void OnAppearanceChange(EntityUid uid, ShuttleTurretComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (AppearanceSystem.TryGetData<int>(uid, ShuttleTurretTierVisuals.Tier, out var tier, args.Component))
            SetTier(uid, args.Sprite, tier);

        if (AppearanceSystem.TryGetData<float>(uid, ShuttleTurretVisuals.Bearing, out var bearing, args.Component))
            SpriteSystem.LayerSetRotation((uid, args.Sprite), "barrel", new Angle(bearing));
    }

    private void SetTier(EntityUid uid, SpriteComponent sprite, int tier)
    {
        if (!SpriteSystem.LayerMapTryGet((uid, sprite), "barrel", out var barrelLayer, false))
            return;

        tier = Math.Clamp(tier, 1, 3);
        SetTieredState(uid, sprite, barrelLayer, tier);
        SetTieredState(uid, sprite, barrelLayer > 0 ? barrelLayer - 1 : 0, tier);
    }

    private void SetTieredState(EntityUid uid, SpriteComponent sprite, int layer, int tier)
    {
        var state = SpriteSystem.LayerGetRsiState((uid, sprite), layer).Name;
        if (string.IsNullOrEmpty(state))
            return;

        if (state.EndsWith("-2", StringComparison.Ordinal) || state.EndsWith("-3", StringComparison.Ordinal))
            state = state[..^2];

        SpriteSystem.LayerSetRsiState((uid, sprite), layer, tier <= 1 ? state : $"{state}-{tier}");
    }
}
