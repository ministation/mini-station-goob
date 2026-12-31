// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Message;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Mini.Payroll;

/// <summary>
/// Tooltip that renders credit markup such as <c>[credit/]</c>; the plain ToolTip string cannot.
/// </summary>
public static class CreditTooltip
{
    private const float TooltipMaxWidth = 500f;

    public static Tooltip Create(string markup, Color? defaultColor = null)
    {
        var label = new RichTextLabel { MaxWidth = TooltipMaxWidth };
        label.SetMarkupPermissive(markup, defaultColor);

        var tooltip = new Tooltip();
        tooltip.GetChild(0).Children.Clear();
        tooltip.GetChild(0).Children.Add(label);
        return tooltip;
    }

    public static void Attach(Control control, string markup, Color? defaultColor = null)
    {
        control.TooltipSupplier = _ => Create(markup, defaultColor);
    }
}
