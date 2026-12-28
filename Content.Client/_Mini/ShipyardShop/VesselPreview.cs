// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Mini.ShipyardShop;

internal static class VesselPreview
{
    public static TextureRect? Create(string vesselId, int size = 110)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        if (!cache.TryGetResource<TextureResource>($"/Textures/_Mini/Interface/Shipyard/Previews/{vesselId}.png", out var preview))
            return null;

        return new TextureRect
        {
            Texture = preview.Texture,
            CanShrink = true,
            SetSize = new Vector2(size),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = Control.VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Pass,
            TooltipSupplier = _ => new TextureRect { Texture = preview.Texture },
        };
    }
}
