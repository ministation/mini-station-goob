// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;

namespace Content.Client.Shuttles;

public sealed class ShuttleTurretVisualizer : VisualizerSystem<ShuttleTurretComponent>
{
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
