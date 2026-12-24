// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client._NF.Shipyard.UI;

/// <summary>
/// Three-column layout for a vessel row: preview frame, wrapping text and the price/actions column.
/// The actions column is measured before the text column, so a long description wraps to the width
/// that is actually left for it instead of being measured at the full row width and drawn over the price.
/// </summary>
public sealed class VesselRowLayout : Container
{
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (ChildCount < 3)
            return base.MeasureOverride(availableSize);

        var frame = GetChild(0);
        var info = GetChild(1);
        var actions = GetChild(2);

        frame.Measure(availableSize);
        var frameWidth = frame.Visible ? Math.Min(frame.DesiredSize.X, availableSize.X) : 0;
        var rest = Math.Max(0, availableSize.X - frameWidth);

        actions.Measure(new Vector2(rest, availableSize.Y));
        var actionsWidth = actions.Visible ? Math.Min(actions.DesiredSize.X, rest) : 0;

        info.Measure(new Vector2(Math.Max(0, rest - actionsWidth), availableSize.Y));

        var width = Math.Min(availableSize.X, frameWidth + info.DesiredSize.X + actionsWidth);
        var height = Math.Max(frame.DesiredSize.Y, Math.Max(info.DesiredSize.Y, actions.DesiredSize.Y));
        return new Vector2(width, height);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (ChildCount < 3)
            return base.ArrangeOverride(finalSize);

        var frame = GetChild(0);
        var info = GetChild(1);
        var actions = GetChild(2);

        var frameWidth = frame.Visible ? Math.Min(frame.DesiredSize.X, finalSize.X) : 0;
        var rest = Math.Max(0, finalSize.X - frameWidth);
        var actionsWidth = actions.Visible ? Math.Min(actions.DesiredSize.X, rest) : 0;
        var infoWidth = Math.Max(0, rest - actionsWidth);

        frame.Arrange(new UIBox2(0, 0, frameWidth, finalSize.Y));
        info.Arrange(new UIBox2(frameWidth, 0, frameWidth + infoWidth, finalSize.Y));
        actions.Arrange(new UIBox2(frameWidth + infoWidth, 0, finalSize.X, finalSize.Y));

        return finalSize;
    }

}