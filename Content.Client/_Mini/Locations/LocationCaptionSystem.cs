// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.GameTicking.Managers;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Station.Components;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Client._Mini.Locations;

/// <summary>
///     Tracks which station or outpost the local player is currently on and shows a caption when it changes.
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
    private ClientGameTicker? _ticker;

    private EntityUid? _trackedEntity;
    private bool _hasLocation;
    private EntityUid? _lastLocation;

    private EntityUid? _resolvedGrid;
    private bool _hasResolvedLocation;
    private EntityUid? _cachedLocation;
    private string _cachedLocationName = string.Empty;
    private int _tickerDataStamp = -1;

    /// <summary>Text of the caption currently being shown, or null when hidden.</summary>
    public string? ActiveText { get; private set; }

    /// <summary>Real time at which the current caption started.</summary>
    public TimeSpan ActiveStart { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new LocationCaptionOverlay(this, _timing, _cache);
        _overlays.AddOverlay(_overlay);

        SubscribeLocalEvent<LocalPlayerAttachedEvent>(OnLocalPlayerAttached);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(OnLocalPlayerDetached);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        if (_overlay != null)
            _overlays.RemoveOverlay(_overlay);
    }

    private void OnLocalPlayerAttached(LocalPlayerAttachedEvent ev)
    {
        ResetTracking();
    }

    private void OnLocalPlayerDetached(LocalPlayerDetachedEvent ev)
    {
        ResetTracking();
        ActiveText = null;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        ResetTracking();
        ActiveText = null;
    }

    private void ResetTracking()
    {
        _trackedEntity = null;
        _hasLocation = false;
        _lastLocation = null;
        InvalidateResolution();
    }

    private void InvalidateResolution()
    {
        _resolvedGrid = null;
        _hasResolvedLocation = false;
        _cachedLocation = null;
        _cachedLocationName = string.Empty;
        _tickerDataStamp = -1;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (ActiveText != null && _timing.RealTime - ActiveStart >= TotalDurationSpan)
            ActiveText = null;

        var local = _player.LocalEntity;
        if (local is not { Valid: true } entity)
        {
            ResetTracking();
            ActiveText = null;
            return;
        }

        if (HasComp<GhostComponent>(entity))
        {
            ResetTracking();
            return;
        }

        if (_trackedEntity != entity)
        {
            _trackedEntity = entity;
            InvalidateResolution();
            _hasLocation = false;
            _lastLocation = null;
        }

        EntityUid? grid = null;
        if (TryComp(entity, out TransformComponent? xform))
            grid = xform.GridUid;

        // Location resolution touches station metadata and net entities; cache it until the grid
        // or late-join station data changes instead of rebuilding it every frame.
        var ticker = GetTicker();
        var tickerStamp = ticker == null ? -1 : ticker.StationNames.Count * 31 + ticker.OutpostStations.Count;
        if (!_hasResolvedLocation || _resolvedGrid != grid || _tickerDataStamp != tickerStamp)
        {
            _resolvedGrid = grid;
            _tickerDataStamp = tickerStamp;
            _hasResolvedLocation = true;
            _cachedLocation = null;
            _cachedLocationName = string.Empty;

            if (grid is { } gridUid &&
                TryResolveLocation(gridUid, out var resolvedLocation, out var resolvedName))
            {
                _cachedLocation = resolvedLocation;
                _cachedLocationName = resolvedName;
            }
        }

        var location = _cachedLocation;
        var locationName = _cachedLocationName;

        // The first seen location (spawn, new mob, round start) is the baseline and shows no caption:
        // the round intro already announces the station there.
        if (!_hasLocation)
        {
            _hasLocation = true;
            _lastLocation = location;
            return;
        }

        if (_lastLocation == location)
            return;

        _lastLocation = location;
        if (location is null || string.IsNullOrEmpty(locationName))
            return;

        ActiveText = locationName;
        ActiveStart = _timing.RealTime;
    }

    /// <summary>
    ///     Resolves the location shown for the given grid. Only station and outpost grids resolve;
    ///     shuttles, ruins, debris and other grids return false.
    /// </summary>
    public bool TryResolveLocation(EntityUid grid, out EntityUid location, out string name)
    {
        location = EntityUid.Invalid;
        name = string.Empty;

        if (!TryComp<StationMemberComponent>(grid, out var member))
            return false;

        var ticker = GetTicker();
        var netGrid = NetEntity.Invalid;
        if (TryGetNetEntity(grid, out var gridNet) && gridNet is { } validGridNet)
            netGrid = validGridNet;

        if (ticker != null && ticker.OutpostStations.Contains(netGrid))
            return TryResolveOutpost(grid, netGrid, ticker, out location, out name);

        var station = member.Station;
        if (station == EntityUid.Invalid)
            return false;

        string? stationName = null;
        if (TryComp(station, out MetaDataComponent? stationMeta) &&
            !string.IsNullOrWhiteSpace(stationMeta.EntityName))
        {
            stationName = stationMeta.EntityName;
        }

        if (stationName == null &&
            ticker != null &&
            TryGetNetEntity(station, out var stationNet) &&
            stationNet is { } validStationNet &&
            ticker.StationNames.TryGetValue(validStationNet, out var tickerStationName) &&
            !string.IsNullOrWhiteSpace(tickerStationName))
        {
            stationName = tickerStationName;
        }

        string? gridName = null;
        if (TryComp(grid, out MetaDataComponent? gridMeta) && !string.IsNullOrWhiteSpace(gridMeta.EntityName))
            gridName = gridMeta.EntityName;

        var hasTickerData = ticker != null && (ticker.StationNames.Count > 0 || ticker.OutpostStations.Count > 0);

        // If late-join data has not reached the client yet, an outpost grid keeps its own name
        // instead of the owning station's name.
        if (!hasTickerData && gridName != null && gridName != stationName)
            return TryResolveOutpost(grid, netGrid, ticker, out location, out name);

        location = station;

        if (stationName != null)
        {
            name = stationName;
            return true;
        }

        if (gridName != null)
        {
            name = gridName;
            return true;
        }

        name = Loc.GetString("location-caption-unnamed-station");
        return true;
    }

    private bool TryResolveOutpost(
        EntityUid grid,
        NetEntity netGrid,
        ClientGameTicker? ticker,
        out EntityUid location,
        out string name)
    {
        location = grid;

        if (ticker != null &&
            ticker.StationNames.TryGetValue(netGrid, out var tickerName) &&
            !string.IsNullOrWhiteSpace(tickerName))
        {
            name = tickerName;
            return true;
        }

        if (TryComp(grid, out MetaDataComponent? gridMeta) && !string.IsNullOrWhiteSpace(gridMeta.EntityName))
        {
            name = gridMeta.EntityName;
            return true;
        }

        name = Loc.GetString("location-caption-unnamed-outpost");
        return true;
    }

    private ClientGameTicker? GetTicker()
    {
        if (_ticker != null)
            return _ticker;

        if (EntityManager.TrySystem<ClientGameTicker>(out var ticker))
            _ticker = ticker;

        return _ticker;
    }
}
