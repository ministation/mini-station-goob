// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.Locations;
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

    /// <summary>Real time at which the current caption started.</summary>
    public TimeSpan ActiveStart { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new LocationCaptionOverlay(this, _timing, _cache);
        _overlays.AddOverlay(_overlay);

        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => ActiveText = null);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => ActiveText = null);
        SubscribeNetworkEvent<LocationCaptionEvent>(OnLocationCaption);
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
        ActiveStart = _timing.RealTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (ActiveText != null && _timing.RealTime - ActiveStart >= TotalDurationSpan)
            ActiveText = null;

        if (_player.LocalEntity is not { Valid: true })
            ActiveText = null;
    }
}
