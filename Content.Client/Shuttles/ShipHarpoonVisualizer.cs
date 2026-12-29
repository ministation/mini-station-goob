// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Maths;

namespace Content.Client.Shuttles;

public sealed class ShipHarpoonVisualizer : VisualizerSystem<ShipHarpoonComponent>
{
    protected override void OnAppearanceChange(EntityUid uid, ShipHarpoonComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        if (AppearanceSystem.TryGetData<float>(uid, ShuttleTurretVisuals.Bearing, out var bearing, args.Component))
            SpriteSystem.LayerSetRotation((uid, args.Sprite), "barrel", new Angle(bearing));
    }
}
