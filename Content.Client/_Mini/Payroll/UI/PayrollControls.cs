using System.Numerics;
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini.Payroll;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

internal static class PayrollControls
{
    public const float CurrencyIconSize = 24f;
    public const float BalanceIconSize = 28f;
    public const float JobIconSize = 24f;

    public static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    public static readonly Color MessageColor = Color.FromHex("#f0883e");
    public static readonly Color ValueColor = Color.FromHex("#c9d1d9");
    public static readonly Color CardBackground = Color.FromHex("#1a1622");
    public static readonly Color CardBorder = Color.FromHex("#8c7da8").WithAlpha(0.25f);
    public static readonly Color AccentColor = Color.FromHex("#8c7da8");

    public static PanelContainer VerticalDivider() => new()
    {
        MinSize = new Vector2(1, 0),
        VerticalExpand = true,
        Margin = new Thickness(12, 0),
        PanelOverride = new StyleBoxFlat { BackgroundColor = Color.FromHex("#3d354d") },
    };

    public static PanelContainer Card(float margin = 10f) => new()
    {
        HorizontalExpand = true,
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = CardBackground,
            BorderColor = CardBorder,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = margin,
            ContentMarginRightOverride = margin,
            ContentMarginTopOverride = margin,
            ContentMarginBottomOverride = margin,
        },
    };

}
