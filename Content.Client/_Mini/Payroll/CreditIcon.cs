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
/// Speso credit icon shown after a numeric amount.
/// </summary>
public sealed class CreditIcon : TextureRect
{
    private const string CashRsiPath = "/Textures/Objects/Economy/cash.rsi";
    public const float DefaultSize = 24f;

    // The RSI frame is 32x32 with the banknote in a 19x11 pixel area; crop around it so the icon reads clearly.
    private static readonly UIBox2 BanknoteRegion = UIBox2.FromDimensions(new Vector2(6, 13), new Vector2(19, 11));

    public CreditIcon() : this(DefaultSize)
    {
    }

    public CreditIcon(float size)
    {
        // In-game spesos, not the donor coin shown in the shop.
        Texture = GetBanknoteTexture();
        SetWidth = size;
        SetHeight = size;
        MaxSize = new Vector2(size, size);
        Stretch = TextureRect.StretchMode.KeepAspectCentered;
        VerticalAlignment = Control.VAlignment.Center;
        MouseFilter = Control.MouseFilterMode.Pass;
        ToolTip = Loc.GetString("stack-credit");
    }

    /// <summary>
    /// Cropped banknote texture used by both the inline icon and screen popups.
    /// </summary>
    public static Texture GetBanknoteTexture()
    {
        var frame = IoCManager.Resolve<IResourceCache>().GetResource<RSIResource>(CashRsiPath).RSI["cash"].Frame0;
        return frame is AtlasTexture atlas
            ? new AtlasTexture(atlas.SourceTexture,
                new UIBox2(atlas.SubRegion.TopLeft + BanknoteRegion.TopLeft,
                    atlas.SubRegion.TopLeft + BanknoteRegion.BottomRight))
            : frame;
    }

    /// <summary>
    /// Builds centered button content with text followed by the credit icon.
    /// </summary>
    public static BoxContainer CreateButtonContent(string text)
    {
        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Align = BoxContainer.AlignMode.Center,
            SeparationOverride = 6,
            VerticalAlignment = Control.VAlignment.Center,
        };
        content.AddChild(new Label
        {
            Text = text,
            VAlign = Label.VAlignMode.Center,
        });
        content.AddChild(new CreditIcon(20f)
        {
            MouseFilter = Control.MouseFilterMode.Ignore,
            ToolTip = null,
        });
        return content;
    }
}
