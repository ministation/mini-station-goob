// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client.Resources;
using Content.Client.UserInterface;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Client._Mini.Ranching;

/// <summary>
/// Happiness bar for the ranch scanner, drawn like the war HUD track but coloured from red to green.
/// </summary>
public sealed class RanchHappinessBarControl : Control
{
    private const float BarScale = 2f;
    private const float BarWidth = 160f;

    private static readonly Color RedColor = Color.FromHex("#D84A4A");
    private static readonly Color YellowColor = Color.FromHex("#E8C848");
    private static readonly Color GreenColor = Color.FromHex("#56D65C");
    private static readonly Color EmptyModulate = Color.FromHex("#252530").WithAlpha(0.55f);

    [Dependency] private readonly IResourceCache _cache = default!;

    private readonly StyleBoxTexture _trackStyle;
    private float _fraction;

    public RanchHappinessBarControl()
    {
        IoCManager.InjectDependencies(this);

        MouseFilter = MouseFilterMode.Ignore;
        HorizontalExpand = true;
        MinHeight = MiniSliderStyles.NativeTrackHeight * BarScale;
        MaxHeight = MiniSliderStyles.NativeTrackHeight * BarScale;

        var tex = _cache.GetTexture(MiniSliderStyles.LongWhiteTrackPath);
        _trackStyle = MiniSliderStyles.CreateLongTrackBox(tex, BarScale);
    }

    /// <summary>
    /// Sets the bar value, clamped between <paramref name="min"/> and <paramref name="max"/>.
    /// </summary>
    public void SetValue(float value, float min, float max)
    {
        var range = max - min;
        _fraction = range > 0f ? Math.Clamp((value - min) / range, 0f, 1f) : 0f;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var box = PixelSizeBox;
        if (box.Width <= 0 || box.Height <= 0)
            return;

        var empty = new StyleBoxTexture(_trackStyle) { Modulate = EmptyModulate };
        empty.Draw(handle, box, UIScale);

        var fillWidth = box.Width * _fraction;
        if (fillWidth <= 0.5f)
            return;

        var color = _fraction < 0.5f
            ? Color.InterpolateBetween(RedColor, YellowColor, _fraction * 2f)
            : Color.InterpolateBetween(YellowColor, GreenColor, (_fraction - 0.5f) * 2f);

        var fill = new StyleBoxTexture(_trackStyle) { Modulate = color };
        fill.Draw(handle, UIBox2.FromDimensions(box.Left, box.Top, fillWidth, box.Height), UIScale);
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return new Vector2(BarWidth, MiniSliderStyles.NativeTrackHeight * BarScale);
    }
}
