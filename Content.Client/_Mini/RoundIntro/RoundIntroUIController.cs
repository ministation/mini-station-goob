// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mini.RoundIntro;
using Content.Client.Gameplay;
using Content.Client.LateJoin;
using Content.Client.Lobby;
using Content.Client.UserInterface.Controls;
using Content.Client.Viewport;
using Robust.Client.UserInterface.Controls;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Robust.Client;
using Robust.Client.Audio;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface.Controllers;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using ClientGameTicker = Content.Client.GameTicking.Managers.ClientGameTicker;

namespace Content.Client._Mini.RoundIntro;

/// <summary>
///     Plays a local, skippable Among Us-style role intro across lobby exit, reveal, and gameplay fade-out.
/// </summary>
public sealed partial class RoundIntroUIController : UIController, IOnSystemChanged<RoundIntroSystem>
{
    [Dependency] private IBaseClient _client = default!;
    [Dependency] private IClientPreferencesManager _preferences = default!;
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IStateManager _state = default!;
    [UISystemDependency] private readonly AudioSystem? _audio = default!;
    [UISystemDependency] private readonly ClientGameTicker? _ticker = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprites = default!;

    internal const float PreFadeDuration = 0.50f;
    internal const float AbruptFadeDuration = 0.20f;
    internal const float LobbyRollbackDuration = 0.50f;
    internal const float LobbyWaitTimeout = 2.80f;
    internal const float RevealBeatDelay = 0.65f;
    internal const float AntagRevealBeatDelay = 0.50f;
    internal const float RoundStartShowDuration = 4.00f;
    internal const float LateJoinShowDuration = 2.00f;
    internal const float PortraitFallbackDelay = 1.50f;
    internal const float HardTimeout = 10.00f;

    // The intro starts in the same frame the client is still loading the map and spawning players.
    // Animating through that stall is what makes it stutter, so the timeline waits for the frames to
    // settle down again. The card is already an opaque backdrop here, so the wait is not visible.
    private const int TimelineWarmupFrames = 3;
    private const float TimelineWarmupMaxSeconds = 2.0f;
    private const float TimelineWarmupFrameSeconds = 1f / 20f;

    private static readonly SoundPathSpecifier CrewIntroSound = new("/Audio/_Mini/Effects/round_intro_crew.ogg");

    private enum IntroPhase : byte
    {
        Idle,
        PreFading,
        Rising,
        Revealed,
        RollingBack,
        Exiting,
    }

    private RoundIntroCard? _card;
    private RoundIntroEvent? _data;
    private EntityUid? _subject;
    private EntityUid? _rampAudio;
    private EntityUid? _revealAudio;
    private NetEntity? _dismissedEntity;
    private ScalingViewport? _pausedViewport;
    private TimeSpan _preFadeStartTime;
    private TimeSpan _rolledBackStartTime;
    private IntroPhase _phase = IntroPhase.Idle;

    private float _totalElapsed;
    private float _preFadeWaitElapsed;
    private float _showElapsed;
    private float _timelineWarmupElapsed;
    private int _timelineWarmupFrames;
    private bool _timelineStarted;
    private bool _portraitAttached;
    private bool _revealTriggered;
    private bool _isLateJoinPreFade;
    private bool _immediateViewportPause;
    private int _resumeViewportFramesRemaining;

    internal bool IsIntroActive => _card != null && _phase != IntroPhase.Idle;
    internal bool IsRevealed => _revealTriggered;

    public void OnSystemLoaded(RoundIntroSystem system)
    {
        system.IntroReceived += OnRoundIntro;
        system.LobbyJoined += OnLobbyJoined;
        system.LobbyStatusReceived += OnLobbyStatus;
        system.LobbyCountdownReceived += OnLobbyCountdown;
        LateJoinGui.AnyJobSelected += OnLateJoinJobSelected;
        _state.OnStateChanged += OnStateChanged;
        _client.RunLevelChanged += OnRunLevelChanged;
    }

    public void OnSystemUnloaded(RoundIntroSystem system)
    {
        system.IntroReceived -= OnRoundIntro;
        system.LobbyJoined -= OnLobbyJoined;
        system.LobbyStatusReceived -= OnLobbyStatus;
        system.LobbyCountdownReceived -= OnLobbyCountdown;
        LateJoinGui.AnyJobSelected -= OnLateJoinJobSelected;
        _state.OnStateChanged -= OnStateChanged;
        _client.RunLevelChanged -= OnRunLevelChanged;
        _dismissedEntity = null;
        _rolledBackStartTime = TimeSpan.Zero;
        Clear(preserveDismissed: false);
    }

    private void OnRunLevelChanged(object? sender, RunLevelChangedEventArgs args)
    {
        if (args.NewLevel != ClientRunLevel.InGame)
        {
            _dismissedEntity = null;
            _rolledBackStartTime = TimeSpan.Zero;
            Clear(preserveDismissed: false);
        }
    }

    private void OnStateChanged(StateChangedEventArgs args)
    {
        if (_card == null)
            return;

        if (args.NewState is GameplayState && args.OldState is LobbyState)
        {
            _card.SetPositionInParent(UIManager.RootControl.ChildCount - 1);
            if ((_card.BackdropAlpha >= 1f || _immediateViewportPause) && _resumeViewportFramesRemaining == 0)
                SetViewportRenderPaused(true);
            return;
        }

        if (args.NewState is LobbyState)
        {
            if (_phase != IntroPhase.Idle && _phase != IntroPhase.RollingBack)
                BeginRollback();
            return;
        }

        Clear(preserveDismissed: false);
    }

    private void OnLobbyJoined()
    {
        _dismissedEntity = null;
        if (_card != null && _phase != IntroPhase.Idle && _phase != IntroPhase.RollingBack)
            BeginRollback();
    }

    private void OnLobbyStatus(TickerLobbyStatusEvent ev)
    {
        if (!ev.Paused && ev.YouAreReady)
            _rolledBackStartTime = TimeSpan.Zero;

        if (_phase == IntroPhase.PreFading && !ev.IsRoundStarted && (_isLateJoinPreFade || !ev.YouAreReady || ev.Paused))
            BeginRollback();
    }

    private void OnLobbyCountdown(TickerLobbyCountdownEvent ev)
    {
        if (!ev.Paused && ev.StartTime != _rolledBackStartTime)
            _rolledBackStartTime = TimeSpan.Zero;

        if (_phase == IntroPhase.PreFading && !_isLateJoinPreFade &&
            (ev.Paused || ev.StartTime > _timing.CurTime + TimeSpan.FromSeconds(PreFadeDuration + 0.25f)))
            BeginRollback();
    }

    private void OnLateJoinJobSelected((NetEntity Station, string JobId) selection)
    {
        if (!_configuration.GetCVar(CCVars.RoundIntro))
            return;

        if (_state.CurrentState is not LobbyState || _phase != IntroPhase.Idle)
            return;

        string? stationName = null;
        _ticker?.StationNames.TryGetValue(selection.Station, out stationName);

        BeginPreFade(
            PreFadeDuration,
            _preferences.Preferences?.SelectedCharacter.Name,
            stationName,
            lateJoin: true,
            startTime: TimeSpan.Zero);
    }

    private void OnRoundIntro(RoundIntroEvent ev)
    {
        if (_state.CurrentState is not (LobbyState or GameplayState))
            return;

        if (_dismissedEntity == ev.Entity)
            return;

        var reuseExistingCard = _card != null && _phase == IntroPhase.PreFading;
        // Pause the world right away: a reused lobby pre-fade card is still translucent, and a map-load
        // stall would freeze a dim live player (bright hair over a dark suit) before the card portrait.
        _immediateViewportPause = true;
        if (!reuseExistingCard)
        {
            Clear(preserveDismissed: false);
            _card = CreateCard();
            _card.StartPreFade(AbruptFadeDuration);
        }

        _data = ev;
        _subject = null;
        _portraitAttached = false;
        _revealTriggered = false;
        _showElapsed = 0f;
        _timelineWarmupElapsed = 0f;
        _timelineWarmupFrames = 0;
        _timelineStarted = false;
        _isLateJoinPreFade = ev.LateJoin;
        _resumeViewportFramesRemaining = 0;

        _card!.ApplyRoleData(ev, _prototypes, _sprites);
        TryAttachPlayerPortrait(forceIfEntityExists: false);

        if (_state.CurrentState is GameplayState && (_card.BackdropAlpha >= 1f || _immediateViewportPause))
            SetViewportRenderPaused(true);

        if (!_card.MotionEnabled())
        {
            TriggerRevealBeat(immediateReducedMotion: true);
        }
        else
        {
            if (ev.RevealSound == null)
                StartRampAudio();

            _phase = IntroPhase.Rising;
        }
    }

    private void StartRampAudio()
    {
        _rampAudio = _audio?.PlayGlobal(CrewIntroSound, Filter.Local(), false)?.Entity;
    }

    private void TriggerRevealBeat(bool immediateReducedMotion = false)
    {
        if (_revealTriggered || _card == null)
            return;

        _revealTriggered = true;
        _phase = IntroPhase.Revealed;
        _card.TriggerReveal();

        if (_data?.RevealSound is { } revealSound)
            _revealAudio = _audio?.PlayGlobal(revealSound, Filter.Local(), false)?.Entity;
        else if (immediateReducedMotion && _rampAudio == null)
            StartRampAudio();
    }

    private RoundIntroCard CreateCard()
    {
        var card = new RoundIntroCard();
        card.SkipRequested += OnSkipRequested;
        UIManager.RootControl.AddChild(card);
        LayoutContainer.SetAnchorPreset(card, LayoutContainer.LayoutPreset.Wide);
        _totalElapsed = 0f;
        return card;
    }

    private void BeginPreFade(
        float duration,
        string? previewName,
        string? previewStation,
        bool lateJoin,
        TimeSpan startTime)
    {
        Clear(preserveDismissed: false);
        _card = CreateCard();
        _card.StartPreFade(duration);
        _card.ShowPreviewIdentity(previewName, previewStation);
        _preFadeStartTime = startTime;
        _preFadeWaitElapsed = 0f;
        _isLateJoinPreFade = lateJoin;
        _immediateViewportPause = false;
        _phase = IntroPhase.PreFading;
    }

    private void BeginRollback()
    {
        if (_card == null || _phase == IntroPhase.RollingBack)
            return;

        if (!_isLateJoinPreFade && _preFadeStartTime > TimeSpan.Zero)
            _rolledBackStartTime = _preFadeStartTime;

        StopRampAudio();
        StopRevealAudio();
        _data = null;
        _subject = null;
        _portraitAttached = false;
        _revealTriggered = false;
        _resumeViewportFramesRemaining = 0;
        _immediateViewportPause = false;
        SetViewportRenderPaused(false);

        _card.StartRollback(LobbyRollbackDuration);
        _phase = IntroPhase.RollingBack;
    }

    private void OnSkipRequested()
    {
        if (_card == null)
            return;

        if (_phase is IntroPhase.RollingBack or IntroPhase.Exiting || _resumeViewportFramesRemaining > 0)
            return;

        if (!_revealTriggered)
            StopRampAudio();

        if (_data != null)
            _dismissedEntity = _data.Entity;

        if (_phase == IntroPhase.PreFading && _state.CurrentState is LobbyState)
        {
            BeginRollback();
            return;
        }

        RequestExit();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        var rawDt = Math.Max(0f, args.DeltaSeconds);
        if (_card == null || _phase == IntroPhase.Idle)
        {
            TryStartLobbyPreFade();
            return;
        }

        _totalElapsed += rawDt;
        if (_totalElapsed >= HardTimeout)
        {
            _dismissedEntity = _data?.Entity ?? _dismissedEntity;
            SetViewportRenderPaused(false);
            Clear(preserveDismissed: true);
            return;
        }

        if (_resumeViewportFramesRemaining > 0)
        {
            _resumeViewportFramesRemaining--;
            if (_resumeViewportFramesRemaining == 0)
            {
                _phase = IntroPhase.Exiting;
                if (_card.BeginExit())
                    Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
            }
            return;
        }

        switch (_phase)
        {
            case IntroPhase.PreFading:
                UpdatePreFading(rawDt);
                break;

            case IntroPhase.Rising:
            case IntroPhase.Revealed:
                UpdateShow(rawDt);
                break;

            case IntroPhase.RollingBack:
                if (_card.AdvanceBackdrop(rawDt))
                    Clear(preserveDismissed: true);
                break;

            case IntroPhase.Exiting:
                if (_card.AdvanceExit(rawDt))
                    Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
                break;
        }
    }

    private void TryStartLobbyPreFade()
    {
        if (!_configuration.GetCVar(CCVars.RoundIntro))
            return;

        if (_state.CurrentState is not LobbyState || _ticker == null)
            return;

        if (_ticker.IsGameStarted || !_ticker.AreWeReady || _ticker.Paused || _ticker.StartTime <= TimeSpan.Zero)
        {
            _rolledBackStartTime = TimeSpan.Zero;
            return;
        }

        if (_ticker.StartTime == _rolledBackStartTime)
            return;

        var remaining = (_ticker.StartTime - _timing.CurTime).TotalSeconds;
        if (remaining > PreFadeDuration || remaining < -1.0)
            return;

        BeginPreFade(
            PreFadeDuration,
            _preferences.Preferences?.SelectedCharacter.Name,
            null,
            lateJoin: false,
            startTime: _ticker.StartTime);
    }

    private void UpdatePreFading(float dt)
    {
        _card!.AdvanceBackdrop(dt);
        _preFadeWaitElapsed += dt;

        if (_state.CurrentState is GameplayState && _card.BackdropAlpha >= 1f)
            SetViewportRenderPaused(true);

        if (!_isLateJoinPreFade && _ticker != null && (!_ticker.AreWeReady || _ticker.Paused))
        {
            BeginRollback();
            return;
        }

        if (_preFadeWaitElapsed >= LobbyWaitTimeout && _state.CurrentState is LobbyState)
            BeginRollback();
    }

    private void UpdateShow(float dt)
    {
        if (_subject is { } currentSubject && _player.LocalEntity != currentSubject)
        {
            Clear(preserveDismissed: true);
            return;
        }

        var card = _card!;
        card.AdvanceBackdrop(dt);

        if (_state.CurrentState is GameplayState && (card.BackdropAlpha >= 1f || _immediateViewportPause))
            SetViewportRenderPaused(true);

        if (!_timelineStarted)
        {
            if (!card.MotionEnabled())
            {
                // Nothing animates with reduced motion, so there is nothing to smooth out.
                _timelineStarted = true;
            }
            else
            {
                _timelineWarmupElapsed += dt;
                _timelineWarmupFrames = dt > TimelineWarmupFrameSeconds ? 0 : _timelineWarmupFrames + 1;
                _timelineStarted = _timelineWarmupFrames >= TimelineWarmupFrames ||
                                   _timelineWarmupElapsed >= TimelineWarmupMaxSeconds;
            }
        }

        if (_timelineStarted)
        {
            var clampedDt = Math.Min(dt, RoundIntroCard.MaxAnimationFrameTime);
            _showElapsed += clampedDt;
            card.AdvanceTimeline(clampedDt);
        }

        if (!_portraitAttached)
            TryAttachPlayerPortrait(_showElapsed >= PortraitFallbackDelay);

        var revealDelay = _data?.RevealSound != null ? AntagRevealBeatDelay : RevealBeatDelay;
        if (!_revealTriggered && _showElapsed >= revealDelay)
            TriggerRevealBeat();

        var requiredHold = _data?.LateJoin == true ? LateJoinShowDuration : RoundStartShowDuration;
        if (_revealTriggered
            && _showElapsed >= requiredHold
            && _state.CurrentState is GameplayState
            && _subject is { } subject
            && _player.LocalEntity == subject)
        {
            _dismissedEntity = _data?.Entity ?? _dismissedEntity;
            RequestExit();
        }
    }

    private void TryAttachPlayerPortrait(bool forceIfEntityExists)
    {
        if (_data == null || _card == null)
            return;

        if (!EntityManager.TryGetEntity(_data.Entity, out var resolved) || resolved is not { } playerEntity)
            return;

        if (_player.LocalEntity != playerEntity)
            return;

        _subject = playerEntity;
        if (forceIfEntityExists || PortraitReady(playerEntity))
        {
            _card.SetPortrait(playerEntity);
            _portraitAttached = true;
        }
    }

    private bool PortraitReady(EntityUid entity)
    {
        if (_sprites == null)
            return true;

        if (!EntityManager.TryGetComponent<SpriteComponent>(entity, out var sprite) ||
            _sprites.GetLocalBounds((entity, sprite)).Size == Vector2.Zero)
            return false;

        return !_sprites.TryGetLayer((entity, sprite), HumanoidVisualLayers.Chest, out var chest, false) ||
               !chest.Blank;
    }

    private void RequestExit()
    {
        if (_card == null)
            return;

        SetViewportRenderPaused(false);
        if (!_card.CanAnimateExit())
        {
            Clear(preserveDismissed: true, stopAudio: !_revealTriggered);
            return;
        }

        // Render two live world frames before beginning the exit dissolve so terrain appears immediately.
        _resumeViewportFramesRemaining = 2;
    }

    private void SetViewportRenderPaused(bool paused)
    {
        if (!paused)
        {
            if (_pausedViewport != null)
            {
                _pausedViewport.RenderPaused = false;
                _pausedViewport = null;
            }

            if (UIManager.ActiveScreen?.GetWidget<MainViewport>()?.Viewport is { } activeViewport)
                activeViewport.RenderPaused = false;
            return;
        }

        if (_pausedViewport != null)
        {
            _pausedViewport.RenderPaused = true;
            return;
        }

        var viewport = UIManager.ActiveScreen?.GetWidget<MainViewport>()?.Viewport;
        if (viewport == null)
            return;

        viewport.RenderPaused = true;
        _pausedViewport = viewport;
    }

    private void StopRampAudio()
    {
        if (_rampAudio is { } ramp && _audio != null)
            _audio.Stop(ramp);
        _rampAudio = null;
    }

    private void StopRevealAudio()
    {
        if (_revealAudio is { } reveal && _audio != null)
            _audio.Stop(reveal);
        _revealAudio = null;
    }

    private void Clear(bool preserveDismissed, bool stopAudio = true)
    {
        SetViewportRenderPaused(false);
        if (stopAudio)
        {
            StopRampAudio();
            StopRevealAudio();
        }
        else
        {
            _rampAudio = null;
            _revealAudio = null;
        }

        if (_card != null)
        {
            _card.SkipRequested -= OnSkipRequested;
            _card.DisposeResources();
            _card.Orphan();
            _card = null;
        }

        _data = null;
        _subject = null;
        _phase = IntroPhase.Idle;
        _totalElapsed = 0f;
        _preFadeWaitElapsed = 0f;
        _showElapsed = 0f;
        _timelineWarmupElapsed = 0f;
        _timelineWarmupFrames = 0;
        _timelineStarted = false;
        _portraitAttached = false;
        _revealTriggered = false;
        _isLateJoinPreFade = false;
        _immediateViewportPause = false;
        _resumeViewportFramesRemaining = 0;

        if (!preserveDismissed)
            _dismissedEntity = null;
    }
}
