// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.Client.Shuttles.UI;

/// <summary>
/// A combat-mode toggle with a sight icon on the left and its label centered in the remaining space.
/// </summary>
public sealed class CombatModeButton : Button
{
    private readonly TextureRect _sight;

    public Texture? Sight
    {
        get => _sight.Texture;
        set => _sight.Texture = value;
    }

    public CombatModeButton()
    {
        _sight = new TextureRect
        {
            HorizontalAlignment = HAlignment.Left,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(9, 0, 0, 0),
            SetSize = new Vector2(24, 24),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        };
        AddChild(_sight);
        Label.Margin = new Thickness(34, 0, 8, 0);
        Label.ClipText = true;
    }
}

