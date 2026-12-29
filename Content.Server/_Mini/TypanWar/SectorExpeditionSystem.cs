// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server._TT.StationHandleJob;
using Content.Server._NF.Roles.Components;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Cargo.Components;
using Content.Shared.Maps;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles.Jobs;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Server.GameObjects;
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
    /// <summary>Random distance bands from the sector centre for Taipan and the pirate cove.</summary>
    public const float SectorOuterRadiusMin = 5200f;
    public const float SectorOuterRadiusMax = 6000f;
    public const float PirateCoveRadiusMin = 7200f;
    public const float PirateCoveRadiusMax = 8000f;
    private const float SectorOuterRadiusJitter = MathF.PI / 4f;
    private const int SectorPlacementAttempts = 32;
    private const string PirateFactionId = "NFPirate";
    private const string TypanFactionId = "Typan";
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
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly TTStationHandleJobSystem _stationJobs = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly NpcFactionSystem _factions = default!;
    [Dependency] private readonly RoleSystem _roles = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private EntityUid? _ntGrid;
    private EntityUid? _ntStation;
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
            Log.Info("Sector: main station layout could not be applied, skipping sector layout.");
            return;
        }

        _layoutApplied = true;
        Log.Info($"Sector: merged stations on map {Transform(_ntGrid!.Value).MapID}.");
        RaiseLocalEvent(new SectorRadarUpdatedEvent());
    }

    private bool TryApplyRoundLayout()
    {
        if (!TryResolveStations(out var ntStation, out var typanStation))
            return false;

        if (!TryComp<StationDataComponent>(ntStation, out var ntData))
            return false;

        var ntGrid = _station.GetLargestGrid((ntStation, ntData));
        if (ntGrid == null)
            return false;

        var ntXform = Transform(ntGrid.Value);
        if (ntXform.MapID == MapId.Nullspace)
            return false;

        UndockStationGrids(ntData);

        var ntMap = ntXform.MapID;
        CenterStationAtOrigin(ntGrid.Value, ntMap);
        _ntGrid = ntGrid;
        _ntStation = ntStation;
        TagStationSide(ntStation, ntData, TypanWarSide.Nanotrasen);

        Angle coveAngle;
        _typanGrid = null;
        if (typanStation.IsValid() &&
            TryComp<StationDataComponent>(typanStation, out var typanData) &&
            _station.GetLargestGrid((typanStation, typanData)) is { } typanGrid &&
            Transform(typanGrid).MapID != MapId.Nullspace)
        {
            UndockStationGrids(typanData);
            var typanMap = Transform(typanGrid).MapID;
            var ignoredByTaipan = new HashSet<EntityUid>(typanData.Grids);
            CollectPirateOutpostGrids(ntStation, ntMap, ignoredByTaipan);
            var typanAabb = GetGridWorldAabb(typanGrid);
            var typanHalfExtents = new Vector2(typanAabb.Width, typanAabb.Height) * 0.5f;
            var typanTarget = PickOuterPosition(ntMap, typanHalfExtents, Angle.Zero, MathF.PI,
                SectorOuterRadiusMin, SectorOuterRadiusMax, ignoredByTaipan);
            MoveTypanStation(typanData, typanGrid, typanTarget, typanMap, ntMap);

            _typanGrid = typanGrid;
            TagStationSide(typanStation, typanData, TypanWarSide.Typan);

            var typanShield = EnsureComp<SectorDeflectorComponent>(typanGrid);
            typanShield.Typan = true;
            _deflector.RefreshBounds(typanGrid, typanShield);
            _deflectorPlacement.Place(typanGrid);
            coveAngle = new Angle(MathF.Atan2(-typanTarget.Y, -typanTarget.X));
        }
        else
        {
            if (!EntityManager.System<LowPopSectorSystem>().IsEnabledNow)
                return false;

            // Low-pop rounds run without Typan: station and pirate cove still get placed and shielded.
            coveAngle = _random.NextAngle();
        }

        if (TryGetPirateOutpostHalfExtents(ntStation, ntMap, out var coveHalfExtents))
        {
            var ignoredByCove = new HashSet<EntityUid>();
            CollectPirateOutpostGrids(ntStation, ntMap, ignoredByCove);
            var coveTarget = PickOuterPosition(ntMap, coveHalfExtents, coveAngle, SectorOuterRadiusJitter,
                PirateCoveRadiusMin, PirateCoveRadiusMax, ignoredByCove);
            RepositionPirateOutpost(ntStation, coveTarget, ntMap);
        }

        var ntShield = EnsureComp<SectorDeflectorComponent>(ntGrid.Value);
        _deflector.RefreshBounds(ntGrid.Value, ntShield);
        _deflectorPlacement.Place(ntGrid.Value);
        SpawnOuterDebris(ntStation, _typanGrid, ntMap, EntityManager.System<LowPopSectorSystem>().GetCurrentWrecksScale());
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

        return ntStation.IsValid();
    }

    private void TagStationSide(EntityUid station, StationDataComponent data, TypanWarSide side)
    {
        SetSide(station, side);
        var mainGrid = _station.GetLargestGrid((station, data));
        foreach (var grid in data.Grids)
        {
            // Pirate outposts stay owned by their station for jobs, but are hidden from everyone except pirates.
            if (HasComp<PirateOutpostComponent>(grid))
            {
                SetSide(grid, side, hideOnRadar: true, pirateOnly: true);
                continue;
            }

            // Player shuttles stay visible to both sides; the home grid, outposts and trade posts do not.
            var hidden = TryComp<IFFComponent>(grid, out var iff) && (iff.Flags & IFFFlags.Hide) != 0;
            var stationFixture = (mainGrid is { } homeGrid && grid == homeGrid) ||
                HasComp<TradeStationComponent>(grid) ||
                HasComp<LateJoinOutpostComponent>(grid) ||
                HasComp<AdventurerOutpostComponent>(grid);
            var visibleShuttle = !hidden && !stationFixture && HasComp<ShuttleComponent>(grid);
            SetSide(grid, side, hideOnRadar: !visibleShuttle);
        }
    }

    private void SetSide(EntityUid uid, TypanWarSide side, bool hideOnRadar = true, bool pirateOnly = false)
    {
        var comp = EnsureComp<SectorStationSideComponent>(uid);
        comp.Side = side;
        comp.HideOnRadar = hideOnRadar;
        comp.PirateOnly = pirateOnly;
        Dirty(uid, comp);
    }

    /// <summary>
    /// Moves the pirate outpost away from the station and the sector centre, to the side opposite Taipan.
    /// </summary>
    public void RepositionPirateOutpost(EntityUid ntStation, Vector2 targetCenter, MapId mapId)
    {
        var query = EntityQueryEnumerator<PirateOutpostComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var grid, out _, out var gridComp, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            if (TryComp<StationMemberComponent>(grid, out var member) && member.Station != ntStation)
                continue;

            var currentCenter = _transform.GetWorldMatrix(xform).TransformBox(gridComp.LocalAABB).Center;
            _transform.SetWorldPosition(grid, _transform.GetWorldPosition(xform) + targetCenter - currentCenter);
            Log.Info($"Sector: moved pirate outpost {grid} to {targetCenter}.");
        }
    }

    private void UndockStationGrids(StationDataComponent stationData)
    {
        foreach (var grid in stationData.Grids.ToList())
            _dock.UndockDocks(grid);
    }

    /// <summary>
    /// Moves every grid on the station map so the NT station AABB centre sits at (0, 0).
    /// </summary>
    private void CenterStationAtOrigin(EntityUid ntGrid, MapId mapId)
    {
        var center = GetGridCenter(ntGrid);
        if (center.LengthSquared() < 0.001f)
            return;

        foreach (var grid in _map.GetAllGrids(mapId).ToList())
            _transform.SetWorldPosition(grid.Owner, _transform.GetWorldPosition(grid.Owner) - center);
    }

    private void MoveTypanStation(
        StationDataComponent typanData,
        EntityUid typanGrid,
        Vector2 targetCenter,
        MapId typanMap,
        MapId ntMap)
    {
        var offset = targetCenter - GetGridCenter(typanGrid);
        // Move every grid of the Typan map, not only station members, so pre-placed shuttles survive the merge.
        IEnumerable<EntityUid> grids = typanMap == ntMap
            ? typanData.Grids
            : _map.GetAllGrids(typanMap).Select(grid => grid.Owner).ToList();

        foreach (var grid in grids)
        {
            var worldPos = _transform.GetWorldPosition(grid);
            _transform.SetMapCoordinates(grid, new MapCoordinates(worldPos + offset, ntMap));
        }
    }

    private Vector2 PickOuterPosition(
        MapId mapId,
        Vector2 halfExtents,
        Angle baseAngle,
        float angleJitter,
        float minRadius,
        float maxRadius,
        HashSet<EntityUid>? ignore = null)
    {
        var target = Vector2.Zero;
        for (var attempt = 0; attempt < SectorPlacementAttempts; attempt++)
        {
            var angle = baseAngle + new Angle(_random.NextFloat(-angleJitter, angleJitter));
            var distance = _random.NextFloat(minRadius, maxRadius);
            target = angle.RotateVec(new Vector2(distance, 0f));
            if (IsPlacementFree(mapId, target, halfExtents, ignore))
                return target;
        }

        return target;
    }

    private bool IsPlacementFree(MapId mapId, Vector2 center, Vector2 halfExtents, HashSet<EntityUid>? ignore)
    {
        var candidate = new Box2(center - halfExtents, center + halfExtents);
        foreach (var grid in _map.GetAllGrids(mapId))
        {
            if (ignore != null && ignore.Contains(grid.Owner))
                continue;

            var other = GetGridWorldAabb(grid.Owner, grid.Comp);
            var intersection = candidate.Intersect(other);
            if (!intersection.IsEmpty() && intersection.Width * intersection.Height > 4f)
                return false;
        }

        return true;
    }

    private void CollectPirateOutpostGrids(EntityUid ntStation, MapId mapId, HashSet<EntityUid> result)
    {
        var query = EntityQueryEnumerator<PirateOutpostComponent, TransformComponent>();
        while (query.MoveNext(out var grid, out _, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            if (TryComp<StationMemberComponent>(grid, out var member) && member.Station != ntStation)
                continue;

            result.Add(grid);
        }
    }

    private bool TryGetPirateOutpostHalfExtents(EntityUid ntStation, MapId mapId, out Vector2 halfExtents)
    {
        halfExtents = default;
        var query = EntityQueryEnumerator<PirateOutpostComponent, MapGridComponent, TransformComponent>();
        while (query.MoveNext(out var grid, out _, out var gridComp, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

            if (TryComp<StationMemberComponent>(grid, out var member) && member.Station != ntStation)
                continue;

            var aabb = GetGridWorldAabb(grid, gridComp);
            halfExtents = new Vector2(aabb.Width, aabb.Height) * 0.5f;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Spawns the station debris group around secondary stations that were moved away from the NT station.
    /// </summary>
    private void SpawnOuterDebris(EntityUid ntStation, EntityUid? typanGrid, MapId mapId, float wrecksScale)
    {
        if (!TryComp<GridSpawnComponent>(ntStation, out var spawn) ||
            !spawn.Groups.TryGetValue("wrecks", out var raw) ||
            raw is not DungeonSpawnGroup wrecks)
            return;

        if (typanGrid is { } taipan && Exists(taipan))
            _shuttle.SpawnDungeonGroupAround(taipan, wrecks, wrecksScale);

        var pirateGrids = new List<EntityUid>();
        var pirates = EntityQueryEnumerator<PirateOutpostComponent, TransformComponent>();
        while (pirates.MoveNext(out var pirateGrid, out _, out var pirateXform))
        {
            if (pirateXform.MapID != mapId)
                continue;

            if (TryComp<StationMemberComponent>(pirateGrid, out var member) && member.Station != ntStation)
                continue;

            pirateGrids.Add(pirateGrid);
        }

        foreach (var pirateGrid in pirateGrids)
            _shuttle.SpawnDungeonGroupAround(pirateGrid, wrecks, wrecksScale);
    }

    public bool TryGetNtStation(out EntityUid ntStation)
    {
        if (_ntStation is { } cached && Exists(cached))
        {
            ntStation = cached;
            return true;
        }

        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_stationJobs.IsTypanFactionStation(uid) &&
                !_stationJobs.IsCentCommFactionStation(uid) &&
                _stationJobs.IsWarNanotrasenStation(uid))
            {
                _ntStation = uid;
                ntStation = uid;
                return true;
            }
        }

        ntStation = EntityUid.Invalid;
        return false;
    }

    public bool HasTypanStation()
    {
        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_stationJobs.IsTypanFactionStation(uid))
                return true;
        }

        return false;
    }

    public void RefreshNtSectorGrids(EntityUid ntStation)
    {
        if (!TryComp<StationDataComponent>(ntStation, out var ntData))
            return;

        TagStationSide(ntStation, ntData, TypanWarSide.Nanotrasen);
        RaiseLocalEvent(new SectorRadarUpdatedEvent());
    }

    /// <summary>
    /// Loads Typan/Aspid mid-round when online exceeds the Typan threshold and attaches it
    /// to the already running NT-centered sector layout without moving the NT station.
    /// </summary>
    public bool TrySpawnTypanMidround()
    {
        if (!_layoutApplied || !TryGetNtStation(out var ntStation) || HasTypanStation() ||
            _ntGrid is not { } ntGrid || !Exists(ntGrid))
            return false;

        var mapProtoId = new ProtoId<GameMapPrototype>(_random.Prob(0.5f) ? "Typan" : "Aspid");
        if (!_prototypes.TryIndex(mapProtoId, out var mapProto))
        {
            Log.Error($"Sector: Typan map prototype '{mapProtoId}' not found for mid-round spawn.");
            return false;
        }

        _ticker.LoadGameMap(mapProto, out var loadedMapId, options: new DeserializationOptions { InitializeMaps = true });

        EntityUid typanStation = EntityUid.Invalid;
        StationDataComponent? typanData = null;
        var stations = EntityQueryEnumerator<StationDataComponent>();
        while (stations.MoveNext(out var uid, out var data))
        {
            if (!_stationJobs.IsTypanFactionStation(uid))
                continue;

            typanStation = uid;
            typanData = data;
            break;
        }

        if (typanData == null || _station.GetLargestGrid((typanStation, typanData)) is not { } typanGrid)
        {
            Log.Error("Sector: Typan map loaded mid-round without a Typan station.");
            return false;
        }

        var ntMap = Transform(ntGrid).MapID;
        var typanMap = Transform(typanGrid).MapID;
        var aabb = GetGridWorldAabb(typanGrid);
        var halfExtents = new Vector2(aabb.Width, aabb.Height) * 0.5f;
        var target = PickOuterPosition(ntMap, halfExtents, Angle.Zero, MathF.PI,
            SectorOuterRadiusMin, SectorOuterRadiusMax);
        MoveTypanStation(typanData, typanGrid, target, typanMap, ntMap);

        _typanGrid = typanGrid;
        TagStationSide(typanStation, typanData, TypanWarSide.Typan);

        var shield = EnsureComp<SectorDeflectorComponent>(typanGrid);
        shield.Typan = true;
        _deflector.RefreshBounds(typanGrid, shield);
        _deflectorPlacement.Place(typanGrid);

        if (typanMap != ntMap && _map.MapExists(typanMap) && !_map.GetAllGrids(typanMap).Any())
            _map.DeleteMap(typanMap);
        else if (loadedMapId != typanMap && _map.MapExists(loadedMapId) && !_map.GetAllGrids(loadedMapId).Any())
            _map.DeleteMap(loadedMapId);

        if (TryComp<GridSpawnComponent>(ntStation, out var spawn) &&
            spawn.Groups.TryGetValue("wrecks", out var raw) &&
            raw is DungeonSpawnGroup wrecks)
        {
            _shuttle.SpawnDungeonGroupAround(typanGrid, wrecks);
        }

        Log.Info($"Sector: spawned and merged Typan station mid-round on map {ntMap}.");
        RaiseLocalEvent(new SectorRadarUpdatedEvent());
        return true;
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
        if (_typanGrid is not { } typanGrid || !Exists(typanGrid))
        {
            Log.Info("Sector expedition: Typan is not in the sector, skipping freighter spawn.");
            return;
        }

        if (_ntGrid is not { } ntGrid || !Exists(ntGrid))
        {
            Log.Error("Sector expedition: cannot spawn freighter, main station grid is missing.");
            return;
        }

        var mapId = Transform(ntGrid).MapID;
        var ntPos = GetGridCenter(ntGrid);
        var typanPos = GetGridCenter(typanGrid);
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
        return GetGridWorldAabb(grid).Center;
    }

    private Box2 GetGridWorldAabb(EntityUid grid)
    {
        if (TryComp<MapGridComponent>(grid, out var mapGrid))
            return GetGridWorldAabb(grid, mapGrid);

        var position = _transform.GetWorldPosition(grid);
        return new Box2(position, position);
    }

    private Box2 GetGridWorldAabb(EntityUid grid, MapGridComponent mapGrid)
    {
        return _transform.GetWorldMatrix(grid).TransformBox(mapGrid.LocalAABB);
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
            var color = side == TypanWarSide.Nanotrasen ? TypanWarColors.Nanotrasen : TypanWarColors.Typan;
            if (grid is { } home && Exists(home))
            {
                result.Add(new SectorNavMarker(
                    MetaData(home).EntityName,
                    GetGridCenter(home),
                    color,
                    SectorNavMarkerKind.Station,
                    GetNetEntity(home)));
            }

            // Own trade posts and outposts are hidden by side from PVS, so expose them as long-range markers of the same side.
            var tradePosts = EntityQueryEnumerator<SectorStationSideComponent, TransformComponent>();
            while (tradePosts.MoveNext(out var tradeGrid, out var tradeSide, out var tradeXform))
            {
                if (!tradeSide.HideOnRadar || tradeSide.PirateOnly || tradeSide.Side != side || tradeXform.MapID != observerMap)
                    continue;

                if ((grid is { } homeGrid && tradeGrid == homeGrid) ||
                    (!HasComp<TradeStationComponent>(tradeGrid) &&
                     !HasComp<LateJoinOutpostComponent>(tradeGrid) &&
                     !HasComp<AdventurerOutpostComponent>(tradeGrid)))
                    continue;

                var tradeName = MetaData(tradeGrid).EntityName;
                if (string.IsNullOrEmpty(tradeName))
                    tradeName = Loc.GetString("shuttle-console-unknown");

                result.Add(new SectorNavMarker(
                    tradeName,
                    GetGridCenter(tradeGrid),
                    color,
                    SectorNavMarkerKind.Station,
                    GetNetEntity(tradeGrid)));
            }
        }

        // The pirate outpost is hidden from everyone except pirates, so only they get its marker.
        if (IsPirateObserver(observer))
        {
            var piratePosts = EntityQueryEnumerator<PirateOutpostComponent, TransformComponent>();
            while (piratePosts.MoveNext(out var pirateGrid, out _, out var pirateXform))
            {
                if (pirateXform.MapID != observerMap)
                    continue;

                var pirateName = MetaData(pirateGrid).EntityName;
                if (string.IsNullOrEmpty(pirateName))
                    pirateName = Loc.GetString("shuttle-console-unknown");

                result.Add(new SectorNavMarker(
                    pirateName,
                    GetGridCenter(pirateGrid),
                    SectorZoneStyles.GetColor(SectorZoneKind.Special),
                    SectorNavMarkerKind.Station,
                    GetNetEntity(pirateGrid)));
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
    public bool IsHiddenFrom(EntityUid grid, TypanWarSide? observerSide, EntityUid? observer = null, EntityUid? actor = null)
    {
        if (!TryComp<SectorStationSideComponent>(grid, out var gridSide))
            return false;

        if (gridSide.PirateOnly)
            return !IsPirateObserver(observer ?? EntityUid.Invalid, actor);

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
                if (TryGetEntitySide(pilot, out side))
                    return true;
            }
        }

        if (TryGetUiActorSide(observer, out side))
            return true;

        if (TryGetEntitySide(observer, out side))
            return true;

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
    /// Resolves the side from the player currently using a radar or shuttle console UI,
    /// which covers mass scanners where the user is not a subscribed pilot.
    /// </summary>
    private bool TryGetUiActorSide(EntityUid observer, out TypanWarSide side)
    {
        side = default;
        if (TryComp<RadarConsoleComponent>(observer, out _))
        {
            foreach (var actorUid in _ui.GetActors(observer, RadarConsoleUiKey.Key))
            {
                if (TryGetEntitySide(actorUid, out side))
                    return true;
            }
        }

        if (TryComp<ShuttleConsoleComponent>(observer, out _))
        {
            foreach (var actorUid in _ui.GetActors(observer, ShuttleConsoleUiKey.Key))
            {
                if (TryGetEntitySide(actorUid, out side))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves the sector side of a mob (or of an entity carried by one): active war faction,
    /// pirate or neutral roles first, then the assigned job. Covers shuttles that are not part
    /// of the station data, so Taipan shuttle crews still see their own trade posts.
    /// </summary>
    private bool TryGetEntitySide(EntityUid entity, out TypanWarSide side)
    {
        side = default;
        var current = entity;
        for (var i = 0; i < 16; i++)
        {
            if (!current.IsValid())
                break;

            if (TryComp<TypanWarFactionComponent>(current, out var faction))
            {
                side = faction.Side;
                return true;
            }

            if (_mind.TryGetMind(current, out var mindId, out _))
            {
                if (_roles.MindHasRole<NFPirateRoleComponent>(mindId))
                    return false;

                if (_stationJobs.MindHasTypanFactionJob(mindId))
                {
                    side = TypanWarSide.Typan;
                    return true;
                }

                if (_jobs.MindTryGetJobId(mindId, out var jobId) && jobId != null)
                {
                    if (TypanWarJobs.IsNeutral(jobId.Value) ||
                        jobId.Value.Id.StartsWith("NFPirate", StringComparison.Ordinal))
                        return false;

                    if (TypanWarJobs.IsTypan(jobId.Value))
                    {
                        side = TypanWarSide.Typan;
                        return true;
                    }

                    side = TypanWarSide.Nanotrasen;
                    return true;
                }

                return false;
            }

            if (!TryComp<TransformComponent>(current, out var xform) ||
                xform.ParentUid == current ||
                !xform.ParentUid.IsValid())
                break;

            current = xform.ParentUid;
        }

        return false;
    }

    /// <summary>
    /// Whether the radar observer is a pirate: an active pirate pilot, a pirate mob, or a
    /// console located on the pirate outpost. Pirates alone may see the pirate outpost.
    /// </summary>
    public bool IsPirateObserver(EntityUid observer, EntityUid? actor = null)
    {
        if (actor is { } actorUid && IsPirate(actorUid))
            return true;

        if (!Exists(observer))
            return false;

        if (TryComp<ShuttleConsoleComponent>(observer, out var console))
        {
            foreach (var pilot in console.SubscribedPilots)
            {
                if (IsPirate(pilot))
                    return true;
            }
        }

        if (TryComp<RadarConsoleComponent>(observer, out _))
        {
            foreach (var uiActor in _ui.GetActors(observer, RadarConsoleUiKey.Key))
            {
                if (IsPirate(uiActor))
                    return true;
            }
        }

        if (TryComp<ShuttleConsoleComponent>(observer, out _))
        {
            foreach (var uiActor in _ui.GetActors(observer, ShuttleConsoleUiKey.Key))
            {
                if (IsPirate(uiActor))
                    return true;
            }
        }

        if (IsPirate(observer))
            return true;

        if (!TryGetGrid(observer, out var grid))
            return false;

        // A console or the outpost grid itself belongs to the pirate outpost; a non-pirate
        // mob or loose item standing there must not be treated as a pirate observer.
        if (HasComp<PirateOutpostComponent>(grid) &&
            (HasComp<MapGridComponent>(observer) ||
             HasComp<ShuttleConsoleComponent>(observer) ||
             HasComp<RadarConsoleComponent>(observer)))
            return true;

        // Mass scanners on a pirate ship do not track pilots themselves; check the ship consoles.
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out _, out var otherConsole, out var otherXform))
        {
            if (otherXform.GridUid != grid)
                continue;

            foreach (var pilot in otherConsole.SubscribedPilots)
            {
                if (IsPirate(pilot))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True for pirate crew: the NFPirate faction, an NFPirate mind role or a pirate job.
    /// </summary>
    public bool IsPirate(EntityUid entity)
    {
        if (!Exists(entity))
            return false;

        var current = entity;
        for (var i = 0; i < 16; i++)
        {
            if (!current.IsValid())
                break;

            if (_factions.IsMember(current, PirateFactionId))
                return true;

            if (_mind.TryGetMind(current, out var mindId, out _))
            {
                if (_roles.MindHasRole<NFPirateRoleComponent>(mindId))
                    return true;

                if (_jobs.MindTryGetJobId(mindId, out var jobId) && jobId != null &&
                    jobId.Value.Id.StartsWith("NFPirate", StringComparison.Ordinal))
                    return true;

                return false;
            }

            if (!TryComp<TransformComponent>(current, out var xform) ||
                xform.ParentUid == current ||
                !xform.ParentUid.IsValid())
                break;

            current = xform.ParentUid;
        }

        return false;
    }

    /// <summary>
    /// True for Taipan crew: the Typan war faction, a Typan mind job or the Typan NPC faction.
    /// </summary>
    public bool IsTypan(EntityUid entity)
    {
        if (!Exists(entity))
            return false;

        var current = entity;
        for (var i = 0; i < 16; i++)
        {
            if (!current.IsValid())
                break;

            if (TryComp<TypanWarFactionComponent>(current, out var faction) &&
                faction.Side == TypanWarSide.Typan)
                return true;

            if (_factions.IsMember(current, TypanFactionId))
                return true;

            if (_mind.TryGetMind(current, out var mindId, out _))
            {
                if (_stationJobs.MindHasTypanFactionJob(mindId))
                    return true;

                if (_jobs.MindTryGetJobId(mindId, out var jobId) && jobId != null &&
                    TypanWarJobs.IsTypan(jobId.Value))
                    return true;

                return false;
            }

            if (!TryComp<TransformComponent>(current, out var xform) ||
                xform.ParentUid == current ||
                !xform.ParentUid.IsValid())
                break;

            current = xform.ParentUid;
        }

        return false;
    }

    /// <summary>
    /// Whether a GPS device or nav-map beacon on <paramref name="entry"/> must be hidden from
    /// <paramref name="observer"/>. Mirrors radar visibility and also covers the war preset,
    /// where merged stations do not carry per-grid side components.
    /// </summary>
    public bool IsGpsEntryHidden(EntityUid entry, EntityUid observer, EntityUid? actor = null)
    {
        if (!TryGetGrid(entry, out var entryGrid))
            return false;

        var observerSide = GetGpsObserverSide(observer, actor);
        if (_layoutApplied && IsHiddenFrom(entryGrid, observerSide, observer, actor))
            return true;

        return IsEnemyWarStation(entryGrid, observerSide);
    }

    private TypanWarSide? GetGpsObserverSide(EntityUid observer, EntityUid? actor)
    {
        if (actor is { } actorUid && TryGetObserverSide(actorUid, out var actorSide))
            return actorSide;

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
        _ntStation = null;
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
