// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Mini.Ranching;

/// <summary>
/// Window of the ranch scanner, styled after the botanist plant analyzer.
/// </summary>
public sealed class RanchScannerWindow : FancyWindow
{
    public readonly RichTextLabel Label;

    public RanchScannerWindow()
    {
        SetSize = new Vector2(430, 480);
        Title = Loc.GetString("ranching-scanner-title");

        Label = new RichTextLabel
        {
            VerticalExpand = true,
            HorizontalExpand = true,
        };

        var scroll = new ScrollContainer
        {
            VerticalExpand = true,
            HorizontalExpand = true,
            Margin = new Thickness(6f),
        };

        scroll.AddChild(Label);
        AddChild(scroll);
    }
}
