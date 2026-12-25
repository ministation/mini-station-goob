// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._TT.StationHandleJob;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Every normal round: merges the Typan station and the NT station onto one map far apart,
/// hides foreign home grids from radar, and spawns the neutral freighter as a midround event.
/// </summary>
public sealed class SectorExpeditionSystem : StationEventSystem<SectorFreightRuleComponent>
{
    private const string WarPresetId = "TypanStationWar";
    private const string NtCrateProto = "CrateNtSurplusBundle";
    private const string TypanCrateProto = "CrateTypanSurplusBundle";
    private const float StationSeparationTiles = 4800f;
    private const float FreighterAlongMin = 0.42f;
    private const float FreighterAlongMax = 0.58f;
    private const float FreighterLateralMax = 420f;
    private static readonly ResPath FreighterPath = new("/Maps/Shuttles/ShuttleEvent/lost_cargo.yml");

    [Dependency] private readonly DockingSystem _dock = default!;
    [Dependency] private readonly SectorDeflectorPlacementSystem _deflectorPlacement = default!;
    [Dependency] private readonly SectorDeflectorSystem _deflector = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly TTStationHandleJobSystem _stationJobs = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private EntityUid? _ntGrid;
    private EntityUid? _typanGrid;
    private EntityUid? _freighterGrid;
    private Vector2 _freighterPosition;
    private bool _layoutApplied;
    private readonly List<EntityUid> _crates = new();
    private readonly HashSet<EntityUid> _tileEnts = new();

    /// <summary>True after the two stations were merged for this round.</summary>
    public bool IsSectorActive => _layoutApplied;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        ResetState();

        // The war preset keeps its own delayed layout and capture-zone rules.
        if ((_ticker.CurrentPreset?.ID ?? _ticker.Preset?.ID) == WarPresetId)
            return;

        if (!TryApplyRoundLayout())
        {
            Log.Info("Sector: Typan station is not present, skipping one-map layout.");
            return;
        }

        _layoutApplied = true;
        Log.Info($"Sector: merged stations on map {Transform(_ntGrid!.Value).MapID} with {StationSeparationTiles} tile offset.");
        RaiseLocalEvent(new SectorRadarUpdatedEvent());
    }

    private bool TryApplyRoundLayout()
    {
        if (!TryResolveStations(out var ntStation, out var typanStation))
            return false;

        if (!TryComp<StationDataComponent>(ntStation, out var ntData) ||
            !TryComp<StationDataComponent>(typanStation, out var typanData))
            return false;

        var ntGrid = _station.GetLargestGrid((ntStation, ntData));
        var typanGrid = _station.GetLargestGrid((typanStation, typanData));
        if (ntGrid == null || typanGrid == null)
            return false;

        var ntXform = Transform(ntGrid.Value);
        var typanXform = Transform(typanGrid.Value);
        if (ntXform.MapID == MapId.Nullspace || typanXform.MapID == MapId.Nullspace)
            return false;

        UndockStationGrids(ntData);
        UndockStationGrids(typanData);

        if (ntXform.MapID != typanXform.MapID)
        {
            var ntMap = ntXform.MapID;
            var ntCenter = _transform.GetWorldPosition(ntGrid.Value);
            var typanCenter = _transform.GetWorldPosition(typanGrid.Value);
            var offset = ntCenter + new Vector2(StationSeparationTiles, 0f) - typanCenter;

            foreach (var grid in typanData.Grids.ToList())
            {
                var worldPos = _transform.GetWorldPosition(grid);
                _transform.SetMapCoordinates(grid, new MapCoordinates(worldPos + offset, ntMap));
            }
        }

        _ntGrid = ntGrid;
        _typanGrid = typanGrid;
        TagStationSide(ntStation, ntData, TypanWarSide.Nanotrasen);
        TagStationSide(typanStation, typanData, TypanWarSide.Typan);
        var ntShield = EnsureComp<SectorDeflectorComponent>(ntGrid.Value);
        var typanShield = EnsureComp<SectorDeflectorComponent>(typanGrid.Value);
        typanShield.Typan = true;
        _deflector.RefreshBounds(ntGrid.Value, ntShield);
        _deflector.RefreshBounds(typanGrid.Value, typanShield);
        _deflectorPlacement.Place(ntGrid.Value);
        _deflectorPlacement.Place(typanGrid.Value);
        return true;
    }

    private bool TryResolveStations(out EntityUid ntStation, out EntityUid typanStation)
    {
        ntStation = EntityUid.Invalid;
        typanStation = EntityUid.Invalid;

        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_stationJobs.IsTypanFactionStation(uid))
            {
                if (!typanStation.IsValid())
                    typanStation = uid;
                continue;
            }

            if (_stationJobs.IsCentCommFactionStation(uid))
                continue;

            if (!ntStation.IsValid() && _stationJobs.IsWarNanotrasenStation(uid))
                ntStation = uid;
        }

        return ntStation.IsValid() && typanStation.IsValid();
    }

    private void TagStationSide(EntityUid station, StationDataComponent data, TypanWarSide side)
    {
        SetSide(station, side);
        foreach (var grid in data.Grids)
        {
            // Player shuttles stay visible to both sides; station fixtures and trade posts do not.
            var hidden = TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
            var visibleShuttle = !hidden && HasComp<ShuttleComponent>(grid) && !HasComp<TradeStationComponent>(grid);
            SetSide(grid, side, hideOnRadar: !visibleShuttle);
        }
    }

    private void SetSide(EntityUid uid, TypanWarSide side, bool hideOnRadar = true)
    {
        var comp = EnsureComp<SectorStationSideComponent>(uid);
        comp.Side = side;
        comp.HideOnRadar = hideOnRadar;
        Dirty(uid, comp);
    }

    private void UndockStationGrids(StationDataComponent stationData)
    {
        foreach (var grid in stationData.Grids.ToList())
            _dock.UndockDocks(grid);
    }

    protected override void Started(EntityUid uid, SectorFreightRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        if (!_layoutApplied && TryApplyRoundLayout())
        {
            _layoutApplied = true;
            RaiseLocalEvent(new SectorRadarUpdatedEvent());
        }

        if (!_layoutApplied)
        {
            Log.Warning("Sector expedition: freighter event started without a two-station layout.");
            return;
        }

        TrySpawnFreighter();
    }

    protected override void Ended(EntityUid uid, SectorFreightRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);
        DespawnFreighter();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_crates.Count > 0)
            ProcessCargo();
    }

    private void DespawnFreighter()
    {
        if (_freighterGrid is { } freighter && Exists(freighter))
            QueueDel(freighter);

        _freighterGrid = null;
        _freighterPosition = Vector2.Zero;
        _crates.Clear();

        if (_layoutApplied)
            RaiseLocalEvent(new SectorRadarUpdatedEvent());
    }

    private void TrySpawnFreighter()
    {
        if (_ntGrid is not { } ntGrid || _typanGrid is not { } typanGrid ||
            !Exists(ntGrid) || !Exists(typanGrid))
        {
            Log.Error("Sector expedition: cannot spawn freighter, station grids are missing.");
            return;
        }

        var mapId = Transform(ntGrid).MapID;
        var ntPos = _transform.GetWorldPosition(ntGrid);
        var typanPos = _transform.GetWorldPosition(typanGrid);
        var delta = typanPos - ntPos;
        var perpendicular = new Vector2(-delta.Y, delta.X);
        if (perpendicular.LengthSquared() > 0.001f)
            perpendicular = Vector2.Normalize(perpendicular);

        var along = MathHelper.Lerp(FreighterAlongMin, FreighterAlongMax, _random.NextFloat());
        var lateral = _random.NextFloat(-FreighterLateralMax, FreighterLateralMax);
        var position = ntPos + delta * along + perpendicular * lateral;

        if (!_loader.TryLoadGrid(
                mapId,
                FreighterPath,
                out var freighter,
                options: new DeserializationOptions { InitializeMaps = true },
                offset: position,
                rot: _random.NextAngle()))
        {
            Log.Error($"Sector expedition: failed to load neutral freighter {FreighterPath}.");
            return;
        }

        _freighterGrid = freighter.Value.Owner;
        RecursiveMapInit(_freighterGrid.Value);
        _freighterPosition = GetGridCenter(_freighterGrid.Value);
        RemComp<CargoShuttleComponent>(_freighterGrid.Value);
        _metaData.SetEntityName(_freighterGrid.Value, Loc.GetString("sector-freighter-name"));

        if (!TrySpawnCrates(_freighterGrid.Value))
            Log.Warning("Sector expedition: not all cargo containers could be placed on the freighter.");

        Log.Info($"Sector expedition: spawned freighter {_freighterGrid} at {_freighterPosition} with {_crates.Count} cargo containers.");
        RaiseLocalEvent(new SectorRadarUpdatedEvent());
    }

    private void ProcessCargo()
    {
        for (var i = _crates.Count - 1; i >= 0; i--)
        {
            var uid = _crates[i];
            if (!Exists(uid) || Deleted(uid))
            {
                _crates.RemoveAt(i);
                continue;
            }

            if (!TryComp<SectorCargoComponent>(uid, out var cargo) || cargo.Delivered)
            {
                _crates.RemoveAt(i);
                continue;
            }

            if (!TryGetGrid(uid, out var grid) || !TryComp<SectorStationSideComponent>(grid, out _))
                continue;

            cargo.Delivered = true;
            _crates.RemoveAt(i);
            Log.Info($"Sector expedition: cargo container {uid} delivered to station grid {grid}.");
        }
    }

    private bool TrySpawnCrates(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var mapGrid))
            return false;

        var tiles = new List<Vector2i>();
        var rator = _map.GetAllTilesEnumerator(grid, mapGrid);
        while (rator.MoveNext(out var tileRef))
        {
            if (!tileRef.Value.Tile.IsEmpty)
                tiles.Add(tileRef.Value.GridIndices);
        }

        if (tiles.Count == 0)
            return false;

        var center = Vector2.Zero;
        foreach (var tile in tiles)
            center += new Vector2(tile.X, tile.Y);
        center /= tiles.Count;
        tiles.Sort((a, b) =>
            (new Vector2(a.X, a.Y) - center).LengthSquared().CompareTo((new Vector2(b.X, b.Y) - center).LengthSquared()));

        var protos = new[] { NtCrateProto, TypanCrateProto };
        var spawned = 0;
        foreach (var tile in tiles)
        {
            if (spawned >= protos.Length)
                break;

            var size = mapGrid.TileSize;
            var box = new Box2(tile.X * size, tile.Y * size, (tile.X + 1) * size, (tile.Y + 1) * size);
            _tileEnts.Clear();
            _lookup.GetLocalEntitiesIntersecting(grid, box, _tileEnts);
            var blocked = false;
            foreach (var ent in _tileEnts)
            {
                if (TryComp<PhysicsComponent>(ent, out var physics) && physics.CanCollide)
                {
                    blocked = true;
                    break;
                }
            }

            if (blocked)
                continue;

            var crate = Spawn(protos[spawned], _map.GridTileToLocal(grid, mapGrid, tile));
            EnsureComp<SectorCargoComponent>(crate);
            _crates.Add(crate);
            spawned++;
        }

        return spawned == protos.Length;
    }

    private Vector2 GetGridCenter(EntityUid grid)
    {
        if (TryComp<MapGridComponent>(grid, out var mapGrid))
            return _transform.GetWorldMatrix(grid).TransformBox(mapGrid.LocalAABB).Center;

        return _transform.GetWorldPosition(grid);
    }

    /// <summary>
    /// Long-range markers for one observer. Foreign home stations are never included.
    /// </summary>
    public List<SectorNavMarker> GetNavMarkers(EntityUid observer, TypanWarSide? observerSide)
    {
        var result = new List<SectorNavMarker>();
        if (!_layoutApplied || !TryGetObserverPosition(observer, out var observerPos))
            return result;

        var observerMap = Transform(observer).MapID;
        if (observerSide is { } side)
        {
            var grid = side == TypanWarSide.Nanotrasen ? _ntGrid : _typanGrid;
            if (grid is { } home && Exists(home))
            {
                var color = side == TypanWarSide.Nanotrasen ? TypanWarColors.Nanotrasen : TypanWarColors.Typan;
                result.Add(new SectorNavMarker(
                    MetaData(home).EntityName,
                    GetGridCenter(home),
                    color,
                    SectorNavMarkerKind.Station,
                    GetNetEntity(home)));
            }

            // Own trade posts are hidden by side from PVS, so expose them as long-range markers of the same side.
            var tradePosts = EntityQueryEnumerator<SectorStationSideComponent, TradeStationComponent, TransformComponent>();
            while (tradePosts.MoveNext(out var tradeGrid, out var tradeSide, out _, out var tradeXform))
            {
                if (!tradeSide.HideOnRadar || tradeSide.Side != side || tradeXform.MapID != observerMap)
                    continue;

                var tradeColor = side == TypanWarSide.Nanotrasen ? TypanWarColors.Nanotrasen : TypanWarColors.Typan;
                var tradeName = MetaData(tradeGrid).EntityName;
                if (string.IsNullOrEmpty(tradeName))
                    tradeName = Loc.GetString("shuttle-console-unknown");

                result.Add(new SectorNavMarker(
                    tradeName,
                    GetGridCenter(tradeGrid),
                    tradeColor,
                    SectorNavMarkerKind.Station,
                    GetNetEntity(tradeGrid)));
            }
        }

        if (_freighterGrid is { } freighter && Exists(freighter) && _crates.Count > 0)
        {
            result.Add(new SectorNavMarker(
                Loc.GetString("sector-nav-distress"),
                _freighterPosition,
                TypanWarColors.Neutral,
                SectorNavMarkerKind.Distress,
                GetNetEntity(freighter)));
        }

        // Registered shuttles are detected only within 1000 tiles; stations and the SOS signal are long-range.
        var observerGrid = TryGetGrid(observer, out var ownGrid) ? ownGrid : EntityUid.Invalid;
        var shuttles = EntityQueryEnumerator<SectorStationSideComponent, ShuttleComponent, TransformComponent>();
        while (shuttles.MoveNext(out var grid, out var gridSide, out _, out var gridXform))
        {
            if (gridSide.HideOnRadar || grid == observerGrid || gridXform.MapID != observerMap)
                continue;

            var center = GetGridCenter(grid);
            if (Vector2.Distance(observerPos, center) > SectorStationSideComponent.ShuttleDetectionRange)
                continue;

            var color = gridSide.Side == TypanWarSide.Nanotrasen ? TypanWarColors.Nanotrasen : TypanWarColors.Typan;
            var name = MetaData(grid).EntityName;
            if (string.IsNullOrEmpty(name))
                name = Loc.GetString("shuttle-console-unknown");

            result.Add(new SectorNavMarker(
                name,
                center,
                color,
                SectorNavMarkerKind.Shuttle,
                GetNetEntity(grid)));
        }

        return result;
    }

    /// <summary>
    /// World position used as the detection origin for shuttles and beacons.
    /// </summary>
    private bool TryGetObserverPosition(EntityUid observer, out Vector2 position)
    {
        position = default;
        if (!Exists(observer))
            return false;

        if (HasComp<MapGridComponent>(observer))
        {
            position = GetGridCenter(observer);
            return true;
        }

        position = _transform.GetWorldPosition(observer);
        return true;
    }

    /// <summary>
    /// True when a grid is a home station or station fixture of the other side.
    /// Shuttle grids carry no side component and stay visible to both sides.
    /// </summary>
    public bool IsHiddenFrom(EntityUid grid, TypanWarSide? observerSide, EntityUid? observer = null)
    {
        if (!TryComp<SectorStationSideComponent>(grid, out var gridSide))
            return false;

        if (gridSide.HideOnRadar)
            return observerSide is not { } side || gridSide.Side != side;

        if (observer is not { } observerUid || !TryGetObserverPosition(observerUid, out var observerPos))
            return true;

        return Vector2.Distance(observerPos, GetGridCenter(grid)) > SectorStationSideComponent.ShuttleDetectionRange;
    }

    /// <summary>
    /// Resolves who is looking at a radar: active pilot faction first, then ship registration.
    /// </summary>
    public bool TryGetObserverSide(EntityUid observer, out TypanWarSide side)
    {
        side = default;
        if (!_layoutApplied)
            return false;

        if (TryComp<ShuttleConsoleComponent>(observer, out var console))
        {
            foreach (var pilot in console.SubscribedPilots)
            {
                if (TryComp<TypanWarFactionComponent>(pilot, out var faction))
                {
                    side = faction.Side;
                    return true;
                }
            }
        }

        if (!TryGetGrid(observer, out var sourceGrid))
            return false;

        if (TryComp<SectorStationSideComponent>(sourceGrid, out var gridSide))
        {
            side = gridSide.Side;
            return true;
        }

        if (TryComp<StationMemberComponent>(sourceGrid, out var member) &&
            TryComp<SectorStationSideComponent>(member.Station, out var stationSide))
        {
            side = stationSide.Side;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether a GPS device or nav-map beacon on <paramref name="entry"/> must be hidden from
    /// <paramref name="observer"/>. Mirrors radar visibility and also covers the war preset,
    /// where merged stations do not carry per-grid side components.
    /// </summary>
    public bool IsGpsEntryHidden(EntityUid entry, EntityUid observer)
    {
        if (!TryGetGrid(entry, out var entryGrid))
            return false;

        var observerSide = GetGpsObserverSide(observer);
        if (_layoutApplied && IsHiddenFrom(entryGrid, observerSide, observer))
            return true;

        return IsEnemyWarStation(entryGrid, observerSide);
    }

    private TypanWarSide? GetGpsObserverSide(EntityUid observer)
    {
        if (TryGetObserverSide(observer, out var side))
            return side;

        // A GPS is usually held in a hand or bag, so check the holder chain for a war faction.
        var current = observer;
        for (var i = 0; i < 16; i++)
        {
            if (TryComp<TypanWarFactionComponent>(current, out var faction))
                return faction.Side;

            if (!TryComp<TransformComponent>(current, out var xform) ||
                xform.ParentUid == current ||
                !xform.ParentUid.IsValid())
                break;

            current = xform.ParentUid;
        }

        if (!TryGetGrid(observer, out var grid) ||
            !TryComp<StationMemberComponent>(grid, out var member))
            return null;

        var ruleQuery = EntityQueryEnumerator<TypanStationWarRuleComponent>();
        while (ruleQuery.MoveNext(out _, out var rule))
        {
            if (rule.NtStation == member.Station)
                return TypanWarSide.Nanotrasen;
            if (rule.TypanStation == member.Station)
                return TypanWarSide.Typan;
        }

        return null;
    }

    private bool IsEnemyWarStation(EntityUid grid, TypanWarSide? observerSide)
    {
        if (!TryComp<StationMemberComponent>(grid, out var member))
            return false;

        var ruleQuery = EntityQueryEnumerator<TypanStationWarRuleComponent>();
        while (ruleQuery.MoveNext(out _, out var rule))
        {
            TypanWarSide? stationSide = rule.NtStation == member.Station
                ? TypanWarSide.Nanotrasen
                : rule.TypanStation == member.Station
                    ? TypanWarSide.Typan
                    : null;

            if (stationSide is { } side)
                return observerSide is not { } observerValue || observerValue != side;
        }

        return false;
    }

    /// <summary>
    /// Resolves a grid even for entities in hands or nested containers.
    /// </summary>
    private bool TryGetGrid(EntityUid uid, out EntityUid grid)
    {
        grid = default;
        var current = uid;
        for (var i = 0; i < 16; i++)
        {
            if (!current.IsValid())
                break;

            if (HasComp<MapGridComponent>(current))
            {
                grid = current;
                return true;
            }

            var xform = Transform(current);
            if (xform.GridUid is { } gridUid)
            {
                grid = gridUid;
                return true;
            }

            if (xform.ParentUid == current || !xform.ParentUid.IsValid())
                break;

            current = xform.ParentUid;
        }

        return false;
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        ResetState();
    }

    private void ResetState()
    {
        _layoutApplied = false;
        _ntGrid = null;
        _typanGrid = null;
        _freighterGrid = null;
        _freighterPosition = Vector2.Zero;
        _crates.Clear();
    }

    /// <summary>
    /// Runs map-init on the loaded freighter and descendants that have not been initialised yet.
    /// </summary>
    private void RecursiveMapInit(EntityUid root)
    {
        var toInitialize = new List<EntityUid> { root };
        for (var i = 0; i < toInitialize.Count; i++)
        {
            var uid = toInitialize[i];
            if (!TryComp(uid, out MetaDataComponent? meta))
                continue;

            if (TryComp(uid, out TransformComponent? xform))
            {
                var children = xform.ChildEnumerator;
                while (children.MoveNext(out var child))
                    toInitialize.Add(child);
            }

            if (meta.EntityLifeStage == EntityLifeStage.MapInitialized)
                continue;

            EntityManager.RunMapInit(uid, meta);
        }
    }
}
