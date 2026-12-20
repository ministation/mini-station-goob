// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client._Mini.Payroll;

/// <summary>
/// Telecrystal icon shown next to TC amounts.
/// </summary>
public sealed class TelecrystalIcon : TextureRect
{
    private const string TelecrystalRsiPath = "/Textures/Objects/Specific/Syndicate/telecrystal.rsi";
    public const float DefaultSize = 24f;

    // The RSI frame is 32x32 with the crystal in a 6x8 pixel area; crop around it so the icon fills its box.
    private static readonly UIBox2 CrystalRegion = UIBox2.FromDimensions(new Vector2(11, 11), new Vector2(10, 10));

    public TelecrystalIcon() : this(DefaultSize)
    {
    }

    public TelecrystalIcon(float size)
    {
        var frame = IoCManager.Resolve<IResourceCache>()
            .GetResource<RSIResource>(TelecrystalRsiPath).RSI["telecrystal"].Frame0;
        Texture = frame is AtlasTexture atlas
            ? new AtlasTexture(atlas.SourceTexture,
                new UIBox2(atlas.SubRegion.TopLeft + CrystalRegion.TopLeft,
                    atlas.SubRegion.TopLeft + CrystalRegion.BottomRight))
            : frame;
        SetWidth = size;
        SetHeight = size;
        MaxSize = new Vector2(size, size);
        Stretch = TextureRect.StretchMode.KeepAspectCentered;
        VerticalAlignment = Control.VAlignment.Center;
        MouseFilter = Control.MouseFilterMode.Pass;
        ToolTip = Loc.GetString("stack-telecrystal");
    }
}
