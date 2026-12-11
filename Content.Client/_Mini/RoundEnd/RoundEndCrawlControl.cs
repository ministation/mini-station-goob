// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using System.Text;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Maths;

namespace Content.Client._Mini.RoundEnd;

/// <summary>
///     Star Wars style opening crawl for the round end summary: the text drifts from the bottom of the
///     screen towards the horizon, shrinking and fading out on the way.
/// </summary>
public sealed class RoundEndCrawlControl : Control
{
    [Dependency] private readonly IResourceCache _resources = default!;

    private static readonly Color TextColor = Color.FromHex("#FFE81F");
    private static readonly Color ShadowColor = Color.FromHex("#000000");
    private static readonly Color HintColor = Color.FromHex("#8C8C7A");
    private static readonly Color BackColor = Color.FromHex("#020305");

    // The text plane is faked in 2D: every line is a copy of the same block scaled about the vanishing
    // point and moved up. Uniform scaling per line is exact for a plane rotated around the X axis, which
    // keeps the line spacing and the glyph size shrinking together (no overlapping lines).
    private const float NearYFraction = 1.08f;
    private const float HorizonFraction = 0.12f;
    private const float ScaleDecay = 0.5f;
    private const float EntryOffset = -0.2f;
    private const float FadeStartScale = 0.30f;
    private const float FadeEndScale = 0.13f;
    private const float LineIntervalTarget = 0.55f;
    private const float MaxCrawlSeconds = 70f;
    private const float EndPadding = 0.8f;
    private const int MaxLines = 90;

    private readonly List<string> _lines = new();
    private readonly List<float> _lineWidths = new();
    private readonly List<string> _source = new();

    private FontResource? _bold;
    private FontResource? _regular;
    private Font? _font;
    private Font? _hintFont;
    private float _maxLineWidth;
    private float _lineGap = 0.15f;
    private float _speed = 0.3f;
    private float _duration = 1f;
    private float _elapsed;
    private bool _layoutDirty = true;

    public event Action? SkipRequested;

    /// <summary>
    ///     Overall fade, driven by the controller during the fade in and out.
    /// </summary>
    public float Opacity { get; set; }

    public bool Finished => _elapsed >= _duration;

    internal IReadOnlyList<string> Lines => _lines;

    public RoundEndCrawlControl()
    {
        IoCManager.InjectDependencies(this);
        MouseFilter = MouseFilterMode.Stop;

        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf", out var bold))
            _bold = bold;
        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf", out var regular))
            _regular = regular;
    }

    public void SetContent(IReadOnlyList<string> paragraphs)
    {
        _source.Clear();
        _source.AddRange(paragraphs);
        _elapsed = 0f;
        _layoutDirty = true;
        EnsureLayout();
    }

    public void Advance(float frameTime)
    {
        if (_elapsed >= _duration)
            return;

        _elapsed = MathF.Min(_duration, _elapsed + Math.Clamp(frameTime, 0f, 0.25f));
    }

    protected override void Resized()
    {
        base.Resized();
        _layoutDirty = true;
        EnsureLayout();
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.Use)
        {
            SkipRequested?.Invoke();
            args.Handle();
        }
    }

    private void EnsureLayout()
    {
        if (!_layoutDirty)
            return;

        _layoutDirty = false;
        _lines.Clear();
        _lineWidths.Clear();

        if (_bold == null)
            return;

        var uiScale = Math.Max(0.1f, UIScale);
        var virtualHeight = Height > 1f ? Height : 720f;
        var virtualWidth = Width > 1f ? Width : 1280f;
        var fontSize = Math.Clamp((int) MathF.Round(virtualHeight * 0.055f), 20, 76);
        var hintSize = Math.Clamp((int) MathF.Round(virtualHeight * 0.018f), 12, 20);
        var font = new VectorFont(_bold, fontSize);
        _font = font;
        _hintFont = _regular != null ? new VectorFont(_regular, hintSize) : font;

        _maxLineWidth = virtualWidth * uiScale * 0.62f;

        var baseLineHeight = font.GetLineHeight(uiScale) * 1.2f;
        var screenHeight = virtualHeight * uiScale;
        _lineGap = baseLineHeight / ((NearYFraction - HorizonFraction) * screenHeight * ScaleDecay);

        var truncated = false;
        foreach (var paragraph in _source)
        {
            if (string.IsNullOrWhiteSpace(paragraph))
            {
                if (!truncated)
                    AddLine(string.Empty, uiScale);
            }
            else
            {
                foreach (var line in Wrap(paragraph.Trim(), font, uiScale))
                {
                    if (_lines.Count >= MaxLines - 1)
                    {
                        truncated = true;
                        break;
                    }

                    AddLine(line, uiScale);
                }
            }

            if (truncated || _lines.Count >= MaxLines - 1)
            {
                truncated = true;
                break;
            }
        }

        if (truncated)
            AddLine("...", uiScale);

        var travel = MathF.Log(1f / FadeEndScale) / ScaleDecay - EntryOffset;
        _speed = _lineGap / LineIntervalTarget;
        var duration = ((Math.Max(1, _lines.Count) - 1) * _lineGap + travel) / _speed + EndPadding;
        if (duration > MaxCrawlSeconds)
        {
            _speed = ((Math.Max(1, _lines.Count) - 1) * _lineGap + travel) / (MaxCrawlSeconds - EndPadding);
            duration = MaxCrawlSeconds;
        }

        _duration = MathF.Max(4f, duration);
        _elapsed = MathF.Min(_elapsed, _duration);
    }

    private void AddLine(string line, float uiScale)
    {
        _lines.Add(line);
        _lineWidths.Add(MeasureWidth(line, uiScale));
    }

    private float MeasureWidth(string text, float uiScale)
    {
        var font = _font;
        if (font == null)
            return 0f;

        var width = 0f;
        foreach (var rune in text.EnumerateRunes())
        {
            if (font.TryGetCharMetrics(rune, uiScale, out var metrics))
                width += metrics.Advance;
        }

        return width;
    }

    private List<string> Wrap(string text, Font font, float uiScale)
    {
        var result = new List<string>();
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var builder = new StringBuilder();
        var width = 0f;
        var spaceWidth = 0f;
        if (font.TryGetCharMetrics(new Rune(' '), uiScale, out var spaceMetrics))
            spaceWidth = spaceMetrics.Advance;

        foreach (var word in words)
        {
            var wordWidth = MeasureWidth(word, uiScale);
            if (builder.Length > 0 && width + spaceWidth + wordWidth > _maxLineWidth)
            {
                result.Add(builder.ToString());
                builder.Clear();
                width = 0f;
            }

            if (builder.Length > 0)
            {
                builder.Append(' ');
                width += spaceWidth;
            }

            // Hard split for a single word longer than the whole line.
            if (wordWidth > _maxLineWidth)
            {
                if (builder.Length > 0)
                {
                    result.Add(builder.ToString());
                    builder.Clear();
                    width = 0f;
                }

                var piece = new StringBuilder();
                var pieceWidth = 0f;
                foreach (var rune in word.EnumerateRunes())
                {
                    var advance = font.TryGetCharMetrics(rune, uiScale, out var metrics) ? metrics.Advance : 0f;
                    if (piece.Length > 0 && pieceWidth + advance > _maxLineWidth)
                    {
                        result.Add(piece.ToString());
                        piece.Clear();
                        pieceWidth = 0f;
                    }

                    piece.Append(rune.ToString());
                    pieceWidth += advance;
                }

                builder.Append(piece);
                width = pieceWidth;
                continue;
            }

            builder.Append(word);
            width += wordWidth;
        }

        if (builder.Length > 0)
            result.Add(builder.ToString());

        return result;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        var opacity = Math.Clamp(Opacity, 0f, 1f);
        if (opacity <= 0.001f)
            return;

        var size = PixelSize;
        if (size.X < 1f || size.Y < 1f)
            return;

        handle.DrawRect(UIBox2.FromDimensions(Vector2.Zero, size), BackColor.WithAlpha(opacity));

        if (_font != null && _lines.Count > 0)
        {
            var uiScale = Math.Max(0.1f, UIScale);
            var h = size.Y;
            var horizon = h * HorizonFraction;
            var span = h * (NearYFraction - HorizonFraction);
            var lineHeight = _font.GetLineHeight(uiScale);
            var prevTransform = handle.GetTransform();

            try
            {
                for (var i = 0; i < _lines.Count; i++)
                {
                    var k = _elapsed * _speed + EntryOffset - i * _lineGap;
                    if (k < EntryOffset)
                        break;

                    var scale = MathF.Exp(-ScaleDecay * k);
                    if (scale < FadeEndScale)
                        continue;

                    var fade = Math.Clamp((scale - FadeEndScale) / (FadeStartScale - FadeEndScale), 0f, 1f);
                    var alpha = fade * fade * opacity;
                    if (alpha <= 0.004f)
                        continue;

                    var lineWidth = _lineWidths[i];
                    if (lineWidth <= 0f && _lines[i].Length == 0)
                        continue;

                    var center = new Vector2(size.X * 0.5f, horizon + span * scale);
                    if (center.Y - lineHeight * scale * 0.5f > h + lineHeight)
                        continue;

                    handle.SetTransform(Matrix3x2.CreateScale(scale, center) * prevTransform);
                    var pos = center - new Vector2(lineWidth, lineHeight) * 0.5f;
                    if (scale > 0.35f)
                    {
                        handle.DrawString(_font,
                            pos + new Vector2(2.5f * uiScale, 2.5f * uiScale),
                            _lines[i],
                            uiScale,
                            ShadowColor.WithAlpha(alpha * 0.55f));
                    }

                    handle.DrawString(_font, pos, _lines[i], uiScale, TextColor.WithAlpha(alpha));
                }
            }
            finally
            {
                handle.SetTransform(prevTransform);
            }
        }

        if (_hintFont != null)
        {
            var uiScale = Math.Max(0.1f, UIScale);
            var hint = Loc.GetString("mini-round-end-cinematic-skip");
            var dims = handle.GetDimensions(_hintFont, hint, uiScale);
            var pos = new Vector2(
                size.X - dims.X - 24f * uiScale,
                size.Y - dims.Y - 18f * uiScale);
            handle.DrawString(_hintFont, pos, hint, uiScale, HintColor.WithAlpha(opacity * 0.55f));
        }
    }
}
