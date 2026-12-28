// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.Locations;
using Content.Shared._Mini.SecurityBounty;
using Content.Shared._Mini.TypanWar;
using Content.Shared.GameTicking;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._Mini.Locations;

/// <summary>
///     Draws the location caption sent by the server when the local player crosses a station or outpost shield.
/// </summary>
public sealed class LocationCaptionSystem : EntitySystem
{
    public const float TypeDuration = 0.45f;
    public const float HoldDuration = 2.4f;
    public const float FadeOutDuration = 0.65f;
    public const float TotalDuration = TypeDuration + HoldDuration + FadeOutDuration;
    private static readonly TimeSpan TotalDurationSpan = TimeSpan.FromSeconds(TotalDuration);

    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IResourceCache _cache = default!;

    private LocationCaptionOverlay? _overlay;

    /// <summary>Text of the caption currently being shown, or null when hidden.</summary>
    public string? ActiveText { get; private set; }

    /// <summary>Optional second-line description of the caption, or null when hidden.</summary>
    public string? ActiveDescription { get; private set; }

    /// <summary>Color of the caption title and description.</summary>
    public Color ActiveColor { get; private set; } = LocationCaptionEvent.DefaultColor;

    /// <summary>Real time at which the current caption started.</summary>
    public TimeSpan ActiveStart { get; private set; }

    /// <summary>Whether a sector strike countdown is currently shown.</summary>
    public bool WarningActive { get; private set; }

    /// <summary>Total duration of the current strike countdown in seconds.</summary>
    public float WarningSeconds { get; private set; }

    /// <summary>Real time at which the current strike countdown started.</summary>
    public TimeSpan WarningStart { get; private set; }

    /// <summary>Whether the wanted warning is currently shown.</summary>
    public bool WantedWarningActive { get; private set; }

    /// <summary>Whether the wanted countdown is frozen because the suspect is inside the wanted zone.</summary>
    public bool WantedWarningPaused { get; private set; }

    /// <summary>Seconds left at the moment the last wanted warning update arrived.</summary>
    public float WantedWarningSeconds { get; private set; }

    /// <summary>Real time at which the current wanted warning started.</summary>
    public TimeSpan WantedWarningStart { get; private set; }

    /// <summary>Seconds left before the wanted warning ends, clamped to zero when inactive.</summary>
    public float WantedWarningRemaining
    {
        get
        {
            if (!WantedWarningActive)
                return 0f;

            if (WantedWarningPaused)
                return WantedWarningSeconds;

            var remaining = WantedWarningSeconds - (float)(_timing.RealTime - WantedWarningStart).TotalSeconds;
            return MathF.Max(0f, remaining);
        }
    }

    /// <summary>Seconds left before the strike lands, clamped to zero when inactive.</summary>
    public float WarningRemaining
    {
        get
        {
            if (!WarningActive)
                return 0f;

            var remaining = WarningSeconds - (float)(_timing.RealTime - WarningStart).TotalSeconds;
            return MathF.Max(0f, remaining);
        }
    }

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new LocationCaptionOverlay(this, _timing, _cache);
        _overlays.AddOverlay(_overlay);

        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => ResetAll());
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => ResetAll());
        SubscribeNetworkEvent<LocationCaptionEvent>(OnLocationCaption);
        SubscribeNetworkEvent<SectorStrikeWarningEvent>(OnSectorStrikeWarning);
        SubscribeNetworkEvent<SecurityWantedWarningEvent>(OnWantedWarning);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);
    }

    private void OnLocationCaption(LocationCaptionEvent ev)
    {
        if (string.IsNullOrWhiteSpace(ev.Text))
            return;

        ActiveText = ev.Text;
        ActiveDescription = string.IsNullOrWhiteSpace(ev.Description) ? null : ev.Description;
        ActiveColor = ev.Color;
        ActiveStart = _timing.RealTime;
    }

    private void OnSectorStrikeWarning(SectorStrikeWarningEvent ev)
    {
        if (ev.RemainingSeconds <= 0f)
        {
            ResetWarning();
            return;
        }

        WarningActive = true;
        WarningSeconds = ev.RemainingSeconds;
        WarningStart = _timing.RealTime;
    }

    private void OnWantedWarning(SecurityWantedWarningEvent ev)
    {
        if (ev.RemainingSeconds <= 0f)
        {
            ResetWantedWarning();
            return;
        }

        WantedWarningActive = true;
        WantedWarningPaused = ev.Paused;
        WantedWarningSeconds = ev.RemainingSeconds;
        WantedWarningStart = _timing.RealTime;
    }

    private void Reset()
    {
        ActiveText = null;
        ActiveDescription = null;
        ActiveColor = LocationCaptionEvent.DefaultColor;
    }

    private void ResetWarning()
    {
        WarningActive = false;
        WarningSeconds = 0f;
        WarningStart = TimeSpan.Zero;
    }

    private void ResetWantedWarning()
    {
        WantedWarningActive = false;
        WantedWarningPaused = false;
        WantedWarningSeconds = 0f;
        WantedWarningStart = TimeSpan.Zero;
    }

    private void ResetAll()
    {
        Reset();
        ResetWarning();
        ResetWantedWarning();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (ActiveText != null && _timing.RealTime - ActiveStart >= TotalDurationSpan)
            Reset();

        if (WarningActive && WarningRemaining <= 0f)
            ResetWarning();

        if (WantedWarningActive && !WantedWarningPaused && WantedWarningRemaining <= 0f)
            ResetWantedWarning();

        if (_player.LocalEntity is not { Valid: true })
            ResetAll();
    }
}
