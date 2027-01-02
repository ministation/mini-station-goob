// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Text;
using Content.Client._Mini.Payroll;
using Content.Client._Mini.RoundIntro;
using Content.Client.Popups;
using Content.Client.Gameplay;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Mini.RoundEnd;

/// <summary>
///     Plays a short cinematic when the round ends: the round intro screen with the result of the round,
///     followed by a Star Wars style crawl of what happened. The regular round end summary window is
///     not opened: the cinematic replaces it.
/// </summary>
public sealed class RoundEndCinematicUIController : UIController
{
    [Dependency] private readonly IStateManager _state = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IConfigurationManager _configuration = default!;

    internal const float PreFadeDuration = 0.35f;
    internal const float RevealDelay = 0.55f;
    internal const float TitleDuration = 2.6f;
    internal const float FadeInDuration = 0.45f;
    internal const float FadeOutDuration = 0.55f;
    internal const float SafetyTimeout = 110f;

    private enum Phase : byte
    {
        Idle,
        Title,
        FadeIn,
        Crawl,
        FadeOut,
    }

    private readonly List<string> _paragraphs = new();
    private readonly List<List<CrawlRun>> _styledParagraphs = new();
    private Phase _phase;
    private float _phaseElapsed;
    private float _totalElapsed;
    private float _crawlOpacity;
    private bool _revealTriggered;
    private RoundEndMessageEvent? _pending;
    // Kept after the cinematic ends so F9 can replay it in the same round.
    private RoundEndMessageEvent? _last;
    private RoundIntroCard? _card;
    private RoundEndCrawlControl? _crawl;

    internal bool IsActive => _phase != Phase.Idle;

    internal IReadOnlyList<string> CrawlParagraphs => _paragraphs;

    internal IReadOnlyList<string> CrawlLines => _crawl?.Lines ?? Array.Empty<string>();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<RoundEndMessageEvent>(OnRoundEnd);
        _state.OnStateChanged += OnStateChanged;
    }

    /// <summary>
    ///     Whether the next round end is shown as a cinematic instead of the regular summary window.
    /// </summary>
    internal bool WillPlay()
    {
        return _configuration.GetCVar(CCVars.RoundEndCinematic)
            && !_configuration.GetCVar(CCVars.ReducedMotion);
    }

    private void OnRoundEnd(RoundEndMessageEvent ev, EntitySessionEventArgs args)
    {
        if (!WillPlay())
            return;

        _pending = ev;
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is not GameplayState)
        {
            Clear();
            _last = null;
        }
    }

    /// <summary>
    ///     Entry point used by the network handler and by tests.
    /// </summary>
    internal void Play(RoundEndMessageEvent ev)
    {
        if (_phase != Phase.Idle)
            return;

        _pending = ev;
    }

    /// <summary>
    ///     Replays the last shown cinematic from the title card. Does nothing if no cinematic was
    ///     shown yet or another one is still playing.
    /// </summary>
    internal void ReplayLast()
    {
        if (_last != null)
            Play(_last);
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_phase == Phase.Idle)
        {
            if (_pending != null)
            {
                var ev = _pending;
                _pending = null;
                Begin(ev);
            }

            return;
        }

        var dt = Math.Clamp(args.DeltaSeconds, 0f, 0.25f);
        _phaseElapsed += dt;
        _totalElapsed += dt;

        if (_totalElapsed >= SafetyTimeout)
        {
            Clear();
            return;
        }

        switch (_phase)
        {
            case Phase.Title:
                UpdateTitle(dt);
                break;
            case Phase.FadeIn:
                UpdateFadeIn(dt);
                break;
            case Phase.Crawl:
                UpdateCrawl(dt);
                break;
            case Phase.FadeOut:
                UpdateFadeOut(dt);
                break;
        }
    }

    private void Begin(RoundEndMessageEvent ev)
    {
        var content = BuildContent(ev);
        _last = ev;
        _paragraphs.Clear();
        _paragraphs.AddRange(content.Crawl);
        _styledParagraphs.Clear();
        _styledParagraphs.AddRange(content.StyledCrawl);

        _phase = Phase.Title;
        _phaseElapsed = 0f;
        _totalElapsed = 0f;
        _revealTriggered = false;

        var card = new RoundIntroCard();
        card.SkipRequested += OnSkipRequested;
        UIManager.RootControl.AddChild(card);
        UIManager.GetUIController<PopupUIController>().BringToFront();
        LayoutContainer.SetAnchorPreset(card, LayoutContainer.LayoutPreset.Wide);
        _card = card;

        card.ApplyRoundEndData(content.Title, content.Subtitle, content.Detail);

        if (_player.LocalEntity is { } local && !EntityManager.Deleted(local))
            card.SetPortrait(local);

        card.StartPreFade(PreFadeDuration);
        if (!card.MotionEnabled())
        {
            _revealTriggered = true;
            card.TriggerReveal();
        }
    }

    private void UpdateTitle(float dt)
    {
        var card = _card;
        if (card == null)
        {
            Clear();
            return;
        }

        card.AdvanceBackdrop(dt);
        card.AdvanceTimeline(dt);

        if (!_revealTriggered && _phaseElapsed >= RevealDelay)
        {
            _revealTriggered = true;
            card.TriggerReveal();
        }

        if (_phaseElapsed >= TitleDuration)
            BeginCrawl(instant: false);
    }

    private void BeginCrawl(bool instant)
    {
        if (_card == null)
        {
            Clear();
            return;
        }

        var crawl = new RoundEndCrawlControl
        {
            Opacity = instant ? 1f : 0f,
        };
        crawl.SkipRequested += OnSkipRequested;
        crawl.SetContent(_styledParagraphs);

        UIManager.RootControl.AddChild(crawl);
        UIManager.GetUIController<PopupUIController>().BringToFront();
        LayoutContainer.SetAnchorPreset(crawl, LayoutContainer.LayoutPreset.Wide);
        _crawl = crawl;
        _crawlOpacity = crawl.Opacity;
        _phaseElapsed = 0f;

        if (instant)
        {
            DisposeCard();
            _phase = Phase.Crawl;
            return;
        }

        _phase = Phase.FadeIn;
    }

    private void UpdateFadeIn(float dt)
    {
        if (_crawl == null)
        {
            Clear();
            return;
        }

        _crawlOpacity = MathF.Min(1f, _crawlOpacity + dt / FadeInDuration);
        _crawl.Opacity = _crawlOpacity;
        if (_crawlOpacity < 1f)
            return;

        // The crawl is opaque now, so the intro screen is no longer visible.
        DisposeCard();
        _phase = Phase.Crawl;
        _phaseElapsed = 0f;
    }

    private void UpdateCrawl(float dt)
    {
        if (_crawl == null)
        {
            Clear();
            return;
        }

        _crawl.Advance(dt);
        if (!_crawl.Finished)
            return;

        _phase = Phase.FadeOut;
        _phaseElapsed = 0f;
    }

    private void UpdateFadeOut(float dt)
    {
        if (_crawl == null)
        {
            Clear();
            return;
        }

        _crawlOpacity = MathF.Max(0f, _crawlOpacity - dt / FadeOutDuration);
        _crawl.Opacity = _crawlOpacity;
        if (_crawlOpacity <= 0f)
            Clear();
    }

    private void OnSkipRequested()
    {
        switch (_phase)
        {
            case Phase.Title:
                // Skip the title screen only, the crawl is the actual round summary.
                BeginCrawl(instant: true);
                break;
            case Phase.FadeIn:
            case Phase.Crawl:
                _phase = Phase.FadeOut;
                _phaseElapsed = 0f;
                break;
            default:
                Clear();
                break;
        }
    }

    private void Clear()
    {
        _pending = null;
        DisposeCard();

        if (_crawl != null)
        {
            _crawl.SkipRequested -= OnSkipRequested;
            _crawl.Orphan();
            _crawl = null;
        }

        _paragraphs.Clear();
        _styledParagraphs.Clear();
        _phase = Phase.Idle;
        _phaseElapsed = 0f;
        _totalElapsed = 0f;
        _crawlOpacity = 0f;
        _revealTriggered = false;
    }

    private void DisposeCard()
    {
        if (_card == null)
            return;

        _card.SkipRequested -= OnSkipRequested;
        _card.DisposeResources();
        _card.Orphan();
        _card = null;
    }

    internal readonly record struct CinematicContent(
        string Title,
        string? Subtitle,
        string? Detail,
        List<string> Crawl,
        List<List<CrawlRun>> StyledCrawl);

    internal static CinematicContent BuildContent(RoundEndMessageEvent ev)
    {
        var textParagraphs = new List<List<CrawlRun>>();
        string? headline = null;

        foreach (var paragraph in ParseCrawl(ev.RoundEndText))
        {
            if (paragraph.Count == 0)
            {
                if (textParagraphs.Count > 0 && textParagraphs[^1].Count > 0)
                    textParagraphs.Add(new List<CrawlRun>());
                continue;
            }

            headline ??= CrawlRuns.PlainText(paragraph);
            textParagraphs.Add(paragraph);
        }

        while (textParagraphs.Count > 0 && textParagraphs[^1].Count == 0)
            textParagraphs.RemoveAt(textParagraphs.Count - 1);

        var gamemode = CollapseWhitespace(ev.GamemodeTitle);
        var details = Loc.GetString("mini-round-end-cinematic-details",
            ("round", ev.RoundId),
            ("duration", FormatDurationText(ev.RoundDuration)),
            ("players", ev.PlayerCount));

        var title = headline ?? gamemode;
        if (title.Length == 0)
            title = Loc.GetString("mini-round-end-cinematic-round-over");

        var crawl = new List<List<CrawlRun>>();
        if (gamemode.Length > 0)
            crawl.Add(Plain(Loc.GetString("mini-round-end-cinematic-gamemode", ("mode", gamemode))));
        crawl.Add(Plain(details));
        crawl.Add(new List<CrawlRun>());
        crawl.AddRange(textParagraphs);

        var antags = 0;
        var observers = 0;
        foreach (var player in ev.AllPlayersEndInfo)
        {
            if (player.Observer)
                observers++;
            else if (player.Antag)
                antags++;
        }

        var statsLines = new List<string>();
        if (antags > 0)
            statsLines.Add(Loc.GetString("mini-round-end-cinematic-stats-antags", ("antags", antags)));
        if (observers > 0)
            statsLines.Add(Loc.GetString("mini-round-end-cinematic-stats-observers", ("observers", observers)));

        if (statsLines.Count > 0)
        {
            crawl.Add(new List<CrawlRun>());
            crawl.Add(Plain(string.Join(" ", statsLines)));
        }

        var crawlText = new List<string>(crawl.Count);
        foreach (var paragraph in crawl)
            crawlText.Add(CrawlRuns.PlainText(paragraph));

        return new CinematicContent(
            title.ToUpperInvariant(),
            gamemode.Length > 0 ? gamemode.ToUpperInvariant() : null,
            details.ToUpperInvariant(),
            crawlText,
            crawl);
    }

    private static List<CrawlRun> Plain(string text)
    {
        return text.Length == 0
            ? new List<CrawlRun>()
            : new List<CrawlRun> { new(text, null) };
    }

    /// <summary>
    ///     Parses the round end text into paragraphs of colored runs: the colors authored in the text are
    ///     kept, the markup is dropped and the whitespace is collapsed. Paragraphs made of item icons (the
    ///     purchased items listing) are dropped: the crawl cannot draw sprites, so only their decorative
    ///     brackets would be left on screen as empty square brackets.
    /// </summary>
    private static List<List<CrawlRun>> ParseCrawl(string text)
    {
        var paragraphs = new List<List<CrawlRun>>();
        var paragraph = new List<CrawlRun>();
        var run = new StringBuilder();
        var colors = new Stack<Color?>();
        Color? runColor = null;
        var pendingSpace = false;
        var hasIcon = false;

        void FlushRun()
        {
            if (run.Length == 0)
                return;

            CrawlRuns.Append(paragraph, new CrawlRun(run.ToString(), runColor));
            run.Clear();
        }

        void FlushParagraph()
        {
            FlushRun();
            // shortcut: a paragraph mixing icons and text is dropped whole, upgrade if the round end text
            // ever puts them on one line.
            if (!hasIcon)
                paragraphs.Add(paragraph);

            paragraph = new List<CrawlRun>();
            pendingSpace = false;
            hasIcon = false;
        }

        void AppendText(string value)
        {
            foreach (var ch in value)
            {
                if (ch == '\n')
                {
                    FlushParagraph();
                    continue;
                }

                if (char.IsWhiteSpace(ch))
                {
                    if (paragraph.Count > 0 || run.Length > 0)
                        pendingSpace = true;
                    continue;
                }

                if (pendingSpace)
                {
                    run.Append(' ');
                    pendingSpace = false;
                }

                run.Append(ch);
            }
        }

        foreach (var node in FormattedMessage.FromMarkupPermissive(text))
        {
            if (node.IsPlainText)
            {
                AppendText(node.Value.StringValue ?? string.Empty);
                continue;
            }

            if (!node.Closing && IsIconNode(node))
            {
                hasIcon = true;
                continue;
            }

            // The crawl draws text only, so keep a readable currency sign instead of the inline icon.
            if (!node.Closing && node.Name == CreditTag.TagName)
            {
                AppendText("$");
                continue;
            }

            if (node.Name != "color")
                continue;

            FlushRun();
            if (node.Closing)
            {
                if (colors.Count > 0)
                    colors.Pop();
                runColor = colors.Count > 0 ? colors.Peek() : null;
            }
            else
            {
                runColor = ResolveColor(node);
                colors.Push(runColor);
            }
        }

        FlushParagraph();
        return paragraphs;
    }

    private static bool IsIconNode(MarkupNode node)
    {
        return node.Name is "tex" or "entityTexture" or "icon";
    }

    private static Color? ResolveColor(MarkupNode node)
    {
        if (node.Value.TryGetColor(out var color))
            return color;

        if (node.Value.TryGetString(out var value))
        {
            if (Color.TryFromName(value, out var named))
                return named;
            if (Color.TryFromHex(value, out var hex))
                return hex;
        }

        return null;
    }
    private static string CollapseWhitespace(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var builder = new StringBuilder(text.Length);
        var pendingSpace = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(ch);
        }

        return builder.ToString();
    }

    private static string FormatDurationText(TimeSpan duration)
    {
        var total = Math.Max(0, (int) duration.TotalSeconds);
        var hours = total / 3600;
        var minutes = total % 3600 / 60;

        if (hours == 0 && minutes == 0)
            return Loc.GetString("mini-round-end-cinematic-duration-under-minute");

        if (hours == 0)
            return Loc.GetString("mini-round-end-cinematic-duration-minutes", ("minutes", minutes));

        if (minutes == 0)
            return Loc.GetString("mini-round-end-cinematic-duration-hours", ("hours", hours));

        return $"{Loc.GetString("mini-round-end-cinematic-duration-hours", ("hours", hours))} {Loc.GetString("mini-round-end-cinematic-duration-minutes", ("minutes", minutes))}";
    }
}
