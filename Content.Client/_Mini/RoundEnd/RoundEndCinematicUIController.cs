// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Text;
using System.Text.RegularExpressions;
using Content.Client._Mini.RoundIntro;
using Content.Client.Gameplay;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.Client._Mini.RoundEnd;

/// <summary>
///     Plays a short cinematic when the round ends: the round intro screen with the result of the round,
///     followed by a Star Wars style crawl of what happened. The regular round end summary window is
///     opened underneath as usual and is revealed once the crawl fades away.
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
    private Phase _phase;
    private float _phaseElapsed;
    private float _totalElapsed;
    private float _crawlOpacity;
    private bool _revealTriggered;
    private RoundEndMessageEvent? _pending;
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

    private void OnRoundEnd(RoundEndMessageEvent ev, EntitySessionEventArgs args)
    {
        if (!_configuration.GetCVar(CCVars.RoundEndCinematic)
            || _configuration.GetCVar(CCVars.ReducedMotion))
        {
            return;
        }

        // The summary window is opened by ClientGameTicker on the same event, so the cinematic is created
        // on the next frame to make sure it stays on top of it.
        _pending = ev;
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (args.NewState is not GameplayState)
            Clear();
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
        _paragraphs.Clear();
        _paragraphs.AddRange(content.Crawl);

        _phase = Phase.Title;
        _phaseElapsed = 0f;
        _totalElapsed = 0f;
        _revealTriggered = false;

        var card = new RoundIntroCard();
        card.SkipRequested += OnSkipRequested;
        UIManager.RootControl.AddChild(card);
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
        crawl.SetContent(_paragraphs);

        UIManager.RootControl.AddChild(crawl);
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
        List<string> Crawl);

    internal static CinematicContent BuildContent(RoundEndMessageEvent ev)
    {
        var textLines = new List<string>();
        string? headline = null;

        foreach (var rawLine in StripMarkup(ev.RoundEndText).Split('\n'))
        {
            var line = CollapseWhitespace(rawLine);
            if (line.Length == 0)
            {
                if (textLines.Count > 0 && textLines[^1].Length > 0)
                    textLines.Add(string.Empty);
                continue;
            }

            headline ??= line;
            textLines.Add(line);
        }

        while (textLines.Count > 0 && textLines[^1].Length == 0)
            textLines.RemoveAt(textLines.Count - 1);

        var gamemode = CollapseWhitespace(ev.GamemodeTitle);
        var details = Loc.GetString("mini-round-end-cinematic-details",
            ("round", ev.RoundId.ToString()),
            ("duration", FormatDuration(ev.RoundDuration)),
            ("players", ev.PlayerCount.ToString()));

        var title = headline ?? gamemode;
        if (title.Length == 0)
            title = Loc.GetString("mini-round-end-cinematic-round-over");

        var paragraphs = new List<string>();
        if (gamemode.Length > 0)
            paragraphs.Add(gamemode.ToUpperInvariant());
        paragraphs.Add(details.ToUpperInvariant());
        paragraphs.Add(string.Empty);
        foreach (var line in textLines)
            paragraphs.Add(line.ToUpperInvariant());

        var antags = 0;
        var observers = 0;
        foreach (var player in ev.AllPlayersEndInfo)
        {
            if (player.Observer)
                observers++;
            else if (player.Antag)
                antags++;
        }

        if (antags > 0 || observers > 0)
        {
            paragraphs.Add(string.Empty);
            paragraphs.Add(Loc.GetString("mini-round-end-cinematic-stats",
                ("antags", antags.ToString()),
                ("observers", observers.ToString()),
                ("players", ev.PlayerCount.ToString())).ToUpperInvariant());
        }

        paragraphs.Add(string.Empty);
        paragraphs.Add(Loc.GetString("mini-round-end-cinematic-footer").ToUpperInvariant());

        return new CinematicContent(
            title.ToUpperInvariant(),
            gamemode.Length > 0 ? gamemode.ToUpperInvariant() : null,
            details.ToUpperInvariant(),
            paragraphs);
    }

    internal static string StripMarkup(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return EscapedBracketRegex.Replace(MarkupRegex.Replace(text, string.Empty), "$1");
    }

    // Plain Regex instances: [GeneratedRegex] subclasses RegexRunner, which the content sandbox forbids.
    private static readonly Regex MarkupRegex = new(@"(?<!\\)\[[^\[\]\n]*\]", RegexOptions.Compiled);
    private static readonly Regex EscapedBracketRegex = new(@"\\([\[\]])", RegexOptions.Compiled);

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

    private static string FormatDuration(TimeSpan duration)
    {
        var total = Math.Max(0, (int) duration.TotalSeconds);
        var hours = total / 3600;
        var minutes = total % 3600 / 60;
        var seconds = total % 60;
        return hours > 0
            ? $"{hours}:{minutes:00}:{seconds:00}"
            : $"{minutes}:{seconds:00}";
    }
}
