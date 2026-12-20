// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini.Payroll;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

internal static class PayrollControls
{
    public static BoxContainer CreditAmount(int amount)
    {
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            VerticalAlignment = Control.VAlignment.Center,
        };
        row.AddChild(new Label { Text = amount.ToString(), VerticalAlignment = Control.VAlignment.Center });
        row.AddChild(new CreditIcon { VerticalAlignment = Control.VAlignment.Center });
        return row;
    }

    public static Label TcAmount(int amount) => new()
    {
        Text = Loc.GetString("payroll-tc-amount", ("amount", amount)),
        VerticalAlignment = Control.VAlignment.Center,
    };

    public static PanelContainer Divider() => new()
    {
        StyleClasses = { "LowDivider" },
        Margin = new Thickness(0, 2),
    };
}
