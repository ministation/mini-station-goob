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
        var maxWidth = bounds.Width * 0.8f;
        var twoLines = TrySplitIntoTwoLines(text,
            line => handle.GetDimensions(_font, line, uiScale).X,
            maxWidth,
            out var first,
            out var second,
            out var secondStart);

        var scale = uiScale;
        if (twoLines)
        {
            var widest = MathF.Max(
                handle.GetDimensions(_font, first, uiScale).X,
                handle.GetDimensions(_font, second, uiScale).X);
            if (widest > maxWidth && widest > 0f)
                scale = uiScale * maxWidth / widest;
        }
        else
        {
            var fullWidth = handle.GetDimensions(_font, text, uiScale).X;
            if (fullWidth > maxWidth && fullWidth > 0f)
                scale = uiScale * maxWidth / fullWidth;
        }

        var centerX = bounds.Left + bounds.Width * 0.5f;
        var top = bounds.Top + MathF.Max(72f * uiScale, bounds.Height * 0.12f);
        var rise = 1f - MathF.Min(1f, elapsed / RiseDuration);
        top -= rise * rise * 10f * uiScale;

        if (!twoLines)
        {
            var width = handle.GetDimensions(_font, text, scale).X;
            DrawLine(handle, _font, visible, new Vector2(centerX - width * 0.5f, top), scale, alpha, uiScale);
            return;
        }

        var lineHeight = handle.GetDimensions(_font, "Ag", scale).Y;
        if (lineHeight <= 0f)
            lineHeight = FontSize * scale * 1.2f;

        var firstCount = Math.Clamp(visible.Length, 0, first.Length);
        if (firstCount > 0)
        {
            var firstWidth = handle.GetDimensions(_font, first, scale).X;
            DrawLine(handle, _font, first[..firstCount], new Vector2(centerX - firstWidth * 0.5f, top),
                scale, alpha, uiScale);
        }

        if (visible.Length > secondStart)
        {
            var secondCount = Math.Min(second.Length, visible.Length - secondStart);
            if (secondCount > 0)
            {
                var secondWidth = handle.GetDimensions(_font, second, scale).X;
                var secondTop = top + lineHeight + 2f * uiScale;
                DrawLine(handle, _font, second[..secondCount], new Vector2(centerX - secondWidth * 0.5f, secondTop),
                    scale, alpha, uiScale);
            }
        }
    }

    private static void DrawLine(DrawingHandleScreen handle, Font font, string text, Vector2 pos, float scale,
        float alpha, float uiScale)
    {
        if (text.Length == 0)
            return;

        // Shadow plus outline keep the title readable over bright station and space backgrounds.
        handle.DrawString(font, pos + new Vector2(0f, 2f * uiScale), text, scale,
            Color.Black.WithAlpha(alpha * 0.7f));
        handle.DrawString(
            font,
            pos,
            text,
            scale,
            CaptionColor.WithAlpha(alpha),
            new TextOutline(1.6f, Color.Black.WithAlpha(alpha * 0.9f)));
    }

    /// <summary>
    ///     Splits a single-line caption exceeding maxWidth into two balanced lines at a whitespace boundary.
    ///     Returns false when the text fits or has no place to break.
    /// </summary>
    public static bool TrySplitIntoTwoLines(
        string text,
        Func<string, float> measure,
        float maxWidth,
        out string first,
        out string second,
        out int secondStart)
    {
        first = text;
        second = string.Empty;
        secondStart = text.Length;

        if (text.Length == 0 || measure(text) <= maxWidth)
            return false;

        var bestBreak = -1;
        var bestStart = -1;
        var bestWidth = float.PositiveInfinity;

        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsWhiteSpace(text[i]))
                continue;

            var leftEnd = i;
            while (leftEnd > 0 && char.IsWhiteSpace(text[leftEnd - 1]))
                leftEnd--;

            var rightStart = i + 1;
            while (rightStart < text.Length && char.IsWhiteSpace(text[rightStart]))
                rightStart++;

            if (leftEnd == 0 || rightStart >= text.Length)
                continue;

            var width = MathF.Max(measure(text[..leftEnd]), measure(text[rightStart..]));
            if (width >= bestWidth)
                continue;

            bestWidth = width;
            bestBreak = leftEnd;
            bestStart = rightStart;
        }

        if (bestBreak <= 0 || bestStart <= bestBreak)
            return false;

        first = text[..bestBreak];
        second = text[bestStart..];
        secondStart = bestStart;
        return true;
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
