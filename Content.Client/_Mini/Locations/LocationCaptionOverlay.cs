// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._Mini.Locations;

/// <summary>
///     Draws the location title in the upper part of the screen: types the text out, holds it, then fades it away.
/// </summary>
public sealed class LocationCaptionOverlay : Overlay
{
    private const int FontSize = 30;
    private const float FadeInDuration = 0.2f;
    private const float RiseDuration = 0.35f;

    private static readonly Color CaptionColor = Color.FromHex("#F3E9D2");

    private readonly LocationCaptionSystem _system;
    private readonly IGameTiming _timing;
    private readonly IResourceCache _cache;

    private Font? _font;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public LocationCaptionOverlay(LocationCaptionSystem system, IGameTiming timing, IResourceCache cache)
    {
        _system = system;
        _timing = timing;
        _cache = cache;
        ZIndex = 100;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return IsActive();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!IsActive() || _system.ActiveText is not { Length: > 0 } text)
            return;

        var bounds = args.ViewportBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var elapsed = (float)(_timing.RealTime - _system.ActiveStart).TotalSeconds;
        var typed = Math.Clamp(elapsed / LocationCaptionSystem.TypeDuration, 0f, 1f);
        var eased = 1f - MathF.Pow(1f - typed, 3f);
        var visible = VisiblePrefix(text, eased);
        if (visible.Length == 0)
            return;

        var alpha = MathF.Min(
            Math.Clamp(elapsed / FadeInDuration, 0f, 1f),
            Math.Clamp((LocationCaptionSystem.TotalDuration - elapsed) / LocationCaptionSystem.FadeOutDuration, 0f, 1f));
        if (alpha <= 0f)
            return;

        _font ??= _cache.GetStack("Bold", size: FontSize);
        var handle = args.ScreenHandle;
        var uiScale = MathF.Max(0.1f, (args.ViewportControl as Control)?.UIScale ?? 1f);

        var scale = uiScale;
        var fullSize = handle.GetDimensions(_font, text, scale);
        var maxWidth = bounds.Width * 0.8f;
        if (fullSize.X > maxWidth && fullSize.X > 0f)
        {
            scale *= maxWidth / fullSize.X;
            fullSize = handle.GetDimensions(_font, text, scale);
        }

        var centerX = bounds.Left + bounds.Width * 0.5f;
        var top = bounds.Top + MathF.Max(72f * uiScale, bounds.Height * 0.12f);
        var rise = 1f - MathF.Min(1f, elapsed / RiseDuration);
        top -= rise * rise * 10f * uiScale;

        var pos = new Vector2(centerX - fullSize.X * 0.5f, top);

        // Shadow plus outline keep the title readable over bright station and space backgrounds.
        handle.DrawString(_font, pos + new Vector2(0f, 2f * uiScale), visible, scale, Color.Black.WithAlpha(alpha * 0.7f));
        handle.DrawString(
            _font,
            pos,
            visible,
            scale,
            CaptionColor.WithAlpha(alpha),
            new TextOutline(1.6f, Color.Black.WithAlpha(alpha * 0.9f)));
    }

    private bool IsActive()
    {
        if (_system.ActiveText is not { Length: > 0 })
            return false;

        var elapsed = _timing.RealTime - _system.ActiveStart;
        return elapsed >= TimeSpan.Zero && elapsed < TimeSpan.FromSeconds(LocationCaptionSystem.TotalDuration);
    }

    private static string VisiblePrefix(string text, float progress)
    {
        if (progress >= 1f)
            return text;

        if (progress <= 0f)
            return string.Empty;

        // Mini: StringInfo not in Robust's sandbox whitelist: any reference to it fails
        // Content.Client type checks on startup. Rune/StringRuneEnumerator are allowed.
        var total = 0;
        foreach (var _ in text.EnumerateRunes())
            total++;

        var count = (int) MathF.Ceiling(total * progress);
        if (count <= 0)
            return string.Empty;

        if (count >= total)
            return text;

        var prefixLength = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            prefixLength += rune.Utf16SequenceLength;
            if (--count == 0)
                break;
        }

        return text[..prefixLength];
    }
}
