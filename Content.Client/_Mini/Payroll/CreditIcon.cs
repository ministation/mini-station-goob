// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Localization;

namespace Content.Client._Mini.Payroll;

/// <summary>
/// Speso credit icon shown after a numeric amount.
/// </summary>
public sealed class CreditIcon : TextureRect
{
    private const string CashRsiPath = "/Textures/Objects/Economy/cash.rsi";

    public CreditIcon()
    {
        // In-game spesos, not the donor coin shown in the shop.
        Texture = IoCManager.Resolve<IResourceCache>().GetResource<RSIResource>(CashRsiPath).RSI["cash"].Frame0;
        SetWidth = 16;
        SetHeight = 16;
        MaxSize = new Vector2(16, 16);
        Stretch = TextureRect.StretchMode.KeepAspectCentered;
        VerticalAlignment = Control.VAlignment.Center;
        MouseFilter = Control.MouseFilterMode.Pass;
        ToolTip = Loc.GetString("stack-credit");
    }
}
