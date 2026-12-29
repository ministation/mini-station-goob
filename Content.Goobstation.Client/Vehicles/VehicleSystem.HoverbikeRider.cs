// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Vehicle.Components;
using Content.Shared.Buckle.Components;
using Robust.Client.GameObjects;

namespace Content.Goobstation.Client.Vehicles;

public sealed partial class VehicleSystem
{
    private void UpdateHoverbikeRiders()
    {
        var query = EntityQueryEnumerator<BuckleComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var buckle, out var riderSprite))
        {
            if (buckle.BuckledTo is not { } strap ||
                !HasComp<HoverbikeComponent>(strap) ||
                !TryComp<SpriteComponent>(strap, out var bikeSprite))
                continue;

            // The bike renders at OverMobs and the rider just below it, so the hull sits over the lower body.
            var depth = bikeSprite.DrawDepth - 1;
            if (riderSprite.DrawDepth != depth)
                _sprite.SetDrawDepth((uid, riderSprite), depth);
        }
    }
}