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
///     Zone captions add a smaller description line under the title.
///     The sector strike countdown and the transient wanted warning are drawn below the caption area.
/// </summary>
public sealed class LocationCaptionOverlay : Overlay
{
    private const int FontSize = 30;
    private const int DescriptionFontSize = 18;
    private const float FadeInDuration = 0.2f;
    private const float RiseDuration = 0.35f;
    private const int WarningTitleFontSize = 26;
    private const int WarningCountdownFontSize = 22;
    private const float WarningOffset = 92f;
    private static readonly Color WarningColor = Color.FromHex("#FF5A5A");

    private readonly LocationCaptionSystem _system;
    private readonly IGameTiming _timing;
    private readonly IResourceCache _cache;

    private Font? _font;
    private Font? _descriptionFont;
    private Font? _warningTitleFont;
    private Font? _warningCountdownFont;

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
        return IsActive() || _system.WarningActive || _system.WantedWarningActive;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var bounds = args.ViewportBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var handle = args.ScreenHandle;
        var uiScale = MathF.Max(0.1f, (args.ViewportControl as Control)?.UIScale ?? 1f);
        var maxWidth = bounds.Width * 0.8f;
        var centerX = bounds.Left + bounds.Width * 0.5f;
        var top = bounds.Top + MathF.Max(72f * uiScale, bounds.Height * 0.12f);

        if (IsActive() && _system.ActiveText is { Length: > 0 } text)
            DrawCaption(handle, text, uiScale, maxWidth, centerX, top);

        var warningTop = top + WarningOffset * uiScale;
        if (_system.WarningActive)
        {
            DrawStrikeWarning(handle, uiScale, maxWidth, centerX, warningTop);
            warningTop += 68f * uiScale;
        }

        if (_system.WantedWarningActive)
            DrawWantedWarning(handle, uiScale, maxWidth, centerX, warningTop);
    }

    private void DrawCaption(DrawingHandleScreen handle, string text, float uiScale, float maxWidth, float centerX,
        float top)
    {
        var elapsed = (float)(_timing.RealTime - _system.ActiveStart).TotalSeconds;
        var typed = Math.Clamp(elapsed / LocationCaptionSystem.TypeDuration, 0f, 1f);
        var eased = 1f - MathF.Pow(1f - typed, 3f);

        var alpha = MathF.Min(
            Math.Clamp(elapsed / FadeInDuration, 0f, 1f),
            Math.Clamp((LocationCaptionSystem.TotalDuration - elapsed) / LocationCaptionSystem.FadeOutDuration, 0f, 1f));
        if (alpha <= 0f)
            return;

        _font ??= _cache.GetStack("Bold", size: FontSize);
        var rise = 1f - MathF.Min(1f, elapsed / RiseDuration);
        top -= rise * rise * 10f * uiScale;

        var titleColor = _system.ActiveColor;
        if (_system.ActiveDescription is { Length: > 0 } description)
        {
            DrawZoneCaption(handle, text, description, eased, alpha, uiScale, maxWidth, centerX, top, titleColor);
            return;
        }

        var visible = VisiblePrefix(text, eased);
        if (visible.Length == 0)
            return;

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

        if (!twoLines)
        {
            var width = handle.GetDimensions(_font, text, scale).X;
            DrawLine(handle, _font, visible, new Vector2(centerX - width * 0.5f, top), scale, alpha, uiScale, titleColor);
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
                scale, alpha, uiScale, titleColor);
        }

        if (visible.Length > secondStart)
        {
            var secondCount = Math.Min(second.Length, visible.Length - secondStart);
            if (secondCount > 0)
            {
                var secondWidth = handle.GetDimensions(_font, second, scale).X;
                var secondTop = top + lineHeight + 2f * uiScale;
                DrawLine(handle, _font, second[..secondCount], new Vector2(centerX - secondWidth * 0.5f, secondTop),
                    scale, alpha, uiScale, titleColor);
            }
        }
    }

    private void DrawStrikeWarning(DrawingHandleScreen handle, float uiScale, float maxWidth, float centerX,
        float top)
    {
        if (!_system.WarningActive)
            return;

        EnsureWarningFonts();
        var titleFont = _warningTitleFont!;
        var countdownFont = _warningCountdownFont!;

        var remaining = _system.WarningRemaining;
        var seconds = remaining > 0f ? Math.Max(1, (int) MathF.Ceiling(remaining)) : 0;
        var title = Loc.GetString("sector-strike-warning-title");
        var countdown = Loc.GetString("sector-strike-warning-countdown", ("seconds", seconds));

        var titleScale = FitScale(handle, titleFont, title, uiScale, maxWidth);
        var titleWidth = handle.GetDimensions(titleFont, title, titleScale).X;
        DrawLine(handle, titleFont, title, new Vector2(centerX - titleWidth * 0.5f, top),
            titleScale, 1f, uiScale, WarningColor);

        var titleHeight = handle.GetDimensions(titleFont, "Ag", titleScale).Y;
        if (titleHeight <= 0f)
            titleHeight = WarningTitleFontSize * titleScale * 1.2f;

        var countdownScale = FitScale(handle, countdownFont, countdown, uiScale, maxWidth);
        var countdownWidth = handle.GetDimensions(countdownFont, countdown, countdownScale).X;
        DrawLine(handle, countdownFont, countdown,
            new Vector2(centerX - countdownWidth * 0.5f, top + titleHeight + 4f * uiScale),
            countdownScale, 1f, uiScale, WarningColor, outlineThickness: 1.3f);
    }

    private void DrawWantedWarning(DrawingHandleScreen handle, float uiScale, float maxWidth, float centerX, float top)
    {
        if (!_system.WantedWarningActive)
            return;

        var elapsed = (float)(_timing.RealTime - _system.WantedWarningStart).TotalSeconds;
        var alpha = MathF.Min(
            Math.Clamp(elapsed / FadeInDuration, 0f, 1f),
            Math.Clamp((LocationCaptionSystem.TotalDuration - elapsed) / LocationCaptionSystem.FadeOutDuration, 0f, 1f));
        if (alpha <= 0f)
            return;

        EnsureWarningFonts();
        var titleFont = _warningTitleFont!;
        var detailFont = _warningCountdownFont!;

        var totalSeconds = Math.Max(0, (int) MathF.Ceiling(_system.WantedWarningSeconds));
        var time = $"{totalSeconds / 60}:{totalSeconds % 60:00}";
        var title = Loc.GetString("security-wanted-warning-title");
        var description = Loc.GetString("security-wanted-warning-desc", ("time", time));

        var titleScale = FitScale(handle, titleFont, title, uiScale, maxWidth);
        var titleWidth = handle.GetDimensions(titleFont, title, titleScale).X;
        DrawLine(handle, titleFont, title, new Vector2(centerX - titleWidth * 0.5f, top),
            titleScale, alpha, uiScale, WarningColor);

        var titleHeight = handle.GetDimensions(titleFont, "Ag", titleScale).Y;
        if (titleHeight <= 0f)
            titleHeight = WarningTitleFontSize * titleScale * 1.2f;

        var descriptionScale = FitScale(handle, detailFont, description, uiScale, maxWidth);
        var descriptionWidth = handle.GetDimensions(detailFont, description, descriptionScale).X;
        DrawLine(handle, detailFont, description,
            new Vector2(centerX - descriptionWidth * 0.5f, top + titleHeight + 4f * uiScale),
            descriptionScale, alpha, uiScale, WarningColor, outlineThickness: 1.3f);
    }

    private void EnsureWarningFonts()
    {
        _warningTitleFont ??= _cache.GetStack("Bold", size: WarningTitleFontSize);
        _warningCountdownFont ??= _cache.GetStack("Regular", size: WarningCountdownFontSize);
    }

    private static float FitScale(DrawingHandleScreen handle, Font font, string text, float uiScale, float maxWidth)
    {
        var width = handle.GetDimensions(font, text, uiScale).X;
        return width > maxWidth && width > 0f ? uiScale * maxWidth / width : uiScale;
    }

    /// <summary>
    ///     Zone captions type the title first and then the description, sharing one progress over their runes.
    /// </summary>
    private void DrawZoneCaption(DrawingHandleScreen handle, string title, string description, float eased, float alpha,
        float uiScale, float maxWidth, float centerX, float top, Color titleColor)
    {
        _descriptionFont ??= _cache.GetStack("Regular", size: DescriptionFontSize);

        var titleRunes = CountRunes(title);
        var totalRunes = titleRunes + CountRunes(description);
        var shown = (int) MathF.Ceiling(totalRunes * eased);
        var titleVisible = TakeRunes(title, Math.Min(titleRunes, shown));
        var descriptionVisible = TakeRunes(description, Math.Max(0, shown - titleRunes));

        var titleScale = uiScale;
        var titleWidth = handle.GetDimensions(_font!, title, uiScale).X;
        if (titleWidth > maxWidth && titleWidth > 0f)
            titleScale = uiScale * maxWidth / titleWidth;

        var descriptionScale = uiScale;
        var descriptionWidth = handle.GetDimensions(_descriptionFont!, description, uiScale).X;
        if (descriptionWidth > maxWidth && descriptionWidth > 0f)
            descriptionScale = uiScale * maxWidth / descriptionWidth;

        var titleHeight = handle.GetDimensions(_font!, "Ag", titleScale).Y;
        if (titleHeight <= 0f)
            titleHeight = FontSize * titleScale * 1.2f;

        if (titleVisible.Length > 0)
        {
            var fullTitleWidth = handle.GetDimensions(_font!, title, titleScale).X;
            DrawLine(handle, _font!, titleVisible, new Vector2(centerX - fullTitleWidth * 0.5f, top),
                titleScale, alpha, uiScale, titleColor);
        }

        if (descriptionVisible.Length > 0)
        {
            var fullDescriptionWidth = handle.GetDimensions(_descriptionFont!, description, descriptionScale).X;
            var descriptionTop = top + titleHeight + 6f * uiScale;
            DrawLine(handle, _descriptionFont!, descriptionVisible,
                new Vector2(centerX - fullDescriptionWidth * 0.5f, descriptionTop),
                descriptionScale, alpha * 0.9f, uiScale, titleColor, outlineThickness: 1.1f);
        }
    }

    private static void DrawLine(DrawingHandleScreen handle, Font font, string text, Vector2 pos, float scale,
        float alpha, float uiScale, Color color, float outlineThickness = 1.6f)
    {
        if (text.Length == 0)
            return;

        // Shadow plus outline keep the text readable over bright station and space backgrounds.
        handle.DrawString(font, pos + new Vector2(0f, 2f * uiScale), text, scale,
            Color.Black.WithAlpha(alpha * 0.7f));
        handle.DrawString(
            font,
            pos,
            text,
            scale,
            color.WithAlpha(alpha),
            new TextOutline(outlineThickness, Color.Black.WithAlpha(alpha * 0.9f)));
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

    private static int CountRunes(string text)
    {
        var total = 0;
        foreach (var _ in text.EnumerateRunes())
            total++;

        return total;
    }

    private static string TakeRunes(string text, int count)
    {
        if (count <= 0)
            return string.Empty;

        var total = CountRunes(text);
        if (count >= total)
            return text;

        // Mini: StringInfo not in Robust's sandbox whitelist: any reference to it fails
        // Content.Client type checks on startup. Rune/StringRuneEnumerator are allowed.
        var prefixLength = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            prefixLength += rune.Utf16SequenceLength;
            if (--count == 0)
                break;
        }

        return text[..prefixLength];
    }

    private static string VisiblePrefix(string text, float progress)
    {
        if (progress >= 1f)
            return text;

        if (progress <= 0f)
            return string.Empty;

        var total = CountRunes(text);
        var count = (int) MathF.Ceiling(total * progress);
        return TakeRunes(text, count);
    }
}
