// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Server.GameTicking;
using Content.Server._Mini.TypanWar;
using Content.Shared.Maps;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.CentComm;

/// <summary>
/// CentComm is normally loaded as a raw grid via <see cref="StationCentcommComponent"/>,
/// which skips gameMap station setup. This creates a real CentComm station entity so
/// StationJobs (ПЦК / стажер ЦК) and job spawn points on the CentComm grid work.
/// Uses the same TTStationHandleJob pattern as Typan so multi-station AssignJobs
/// does not bury these slots and overflow onto Typan as Passenger.
/// </summary>
public sealed class CentCommJobsStationSystem : EntitySystem
{
    private const string CentCommGameMapId = "CentComm";
    private const string CentCommStationId = "centcomm";

    private static readonly EntProtoId AssistantSpawnPoint = "SpawnPointCentralCommandAssistant";
    private static readonly EntProtoId LateJoinSpawnPoint = "SpawnPointLateJoinCentComm";

    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly StationJobsSystem _stationJobs = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationCentcommComponent, StationPostInitEvent>(OnStationPostInit);
    }

    private void OnStationPostInit(Entity<StationCentcommComponent> ent, ref StationPostInitEvent args)
    {
        if (ent.Comp.Entity is not { } centcommGrid)
            return;

        // Station war does not use CentComm staff; keep the grid for emergencies, but no station/jobs.
        if (IsWarModeActive())
            return;

        // Shared CentComm across multiple stations - only set up once.
        if (HasComp<StationMemberComponent>(centcommGrid))
        {
            EnsureCentCommSpawnPoints(centcommGrid);
            return;
        }

        if (!_prototypes.TryIndex<GameMapPrototype>(CentCommGameMapId, out var gameMap) ||
            !gameMap.Stations.TryGetValue(CentCommStationId, out var stationConfig))
        {
            Log.Error($"CentComm gameMap '{CentCommGameMapId}' / station '{CentCommStationId}' missing; cannot register CentComm jobs.");
            return;
        }

        var name = Loc.GetString("map-name-centcomm");
        var station = _station.InitializeNewStation(stationConfig, new[] { centcommGrid }, name);
        ApplyJobGate(station);
        EnsureCentCommSpawnPoints(centcommGrid);
        Log.Info($"Registered CentComm station {ToPrettyString(station)} on grid {ToPrettyString(centcommGrid)} for jobs spawning.");
    }

    private bool IsWarModeActive()
    {
        if (TypanStationWarRuleSystem.IsModeActive)
            return true;

        var preset = _gameTicker.CurrentPreset ?? _gameTicker.Preset;
        return preset?.ID == "TypanStationWar";
    }

    /// <summary>
    /// Jobs from <see cref="CentCommJobGateComponent"/> are for big servers only:
    /// zero their round-start and mid-round slots while the online count is too low.
    /// </summary>
    private void ApplyJobGate(EntityUid station)
    {
        if (!TryComp<CentCommJobGateComponent>(station, out var gate) || gate.Jobs.Count == 0
            || _playerManager.PlayerCount > gate.MinPlayers)
        {
            return;
        }

        foreach (var job in gate.Jobs)
            _stationJobs.TrySetJobSlots(station, job, 0);

        Log.Info($"CentComm job gate: closed {gate.Jobs.Count} job(s) at {_playerManager.PlayerCount} online (limit {gate.MinPlayers}).");
    }

    /// <summary>
    /// Map markers can be missing or fail to load; ensure the assistant and latejoin spawners exist
    /// on the CentComm grid at the CentCom Office warp (never grid origin - that is empty space).
    /// Other role spawn points are placed by the map itself.
    /// </summary>
    private void EnsureCentCommSpawnPoints(EntityUid centcommGrid)
    {
        var hasAssistant = false;
        var hasLateJoin = false;

        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out var spawn, out var xform))
        {
            if (xform.GridUid != centcommGrid && xform.ParentUid != centcommGrid)
                continue;

            if (spawn.Job == "CentralCommandAssistant")
                hasAssistant = true;
            else if (spawn.SpawnType == SpawnPointType.LateJoin && spawn.Job == null)
                hasLateJoin = true;
        }

        if (hasAssistant && hasLateJoin)
            return;

        if (!TryGetCentCommInteriorCoords(centcommGrid, out var origin))
        {
            Log.Error($"CentComm grid {ToPrettyString(centcommGrid)} has no warp/interior anchor; cannot ensure spawn points.");
            return;
        }

        Log.Warning($"CentComm spawn markers incomplete (assistant={hasAssistant}, latejoin={hasLateJoin}); spawning missing markers at {origin}.");

        if (!hasAssistant)
            SpawnAt(AssistantSpawnPoint, origin);
        if (!hasLateJoin)
            SpawnAt(LateJoinSpawnPoint, origin);
    }

    private bool TryGetCentCommInteriorCoords(EntityUid centcommGrid, out EntityCoordinates coords)
    {
        // All CentComm roles spawn at the CentCom Office warp; never use the far away
        // "CentCom" arrival warp or grid origin (which is empty space).
        if (TryGetWarpOnGrid(centcommGrid, "CentCom Office", out coords))
            return true;

        if (TryGetWarpOnGrid(centcommGrid, "CentCom", out coords))
            return true;

        var warps = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warps.MoveNext(out _, out var warp, out var xform))
        {
            if (xform.GridUid != centcommGrid && xform.ParentUid != centcommGrid)
                continue;

            if (warp.Location != null &&
                warp.Location.Contains("CentCom", StringComparison.OrdinalIgnoreCase))
            {
                coords = xform.Coordinates;
                return true;
            }
        }

        warps = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warps.MoveNext(out _, out _, out var xform))
        {
            if (xform.GridUid != centcommGrid && xform.ParentUid != centcommGrid)
                continue;

            coords = xform.Coordinates;
            return true;
        }

        if (TryComp(centcommGrid, out MapGridComponent? grid))
        {
            coords = new EntityCoordinates(centcommGrid, grid.LocalAABB.Center);
            return true;
        }

        coords = default;
        return false;
    }

    private bool TryGetWarpOnGrid(EntityUid grid, string location, out EntityCoordinates coords)
    {
        var warps = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warps.MoveNext(out _, out var warp, out var xform))
        {
            if (xform.GridUid != grid && xform.ParentUid != grid)
                continue;

            if (warp.Location != location)
                continue;

            coords = xform.Coordinates;
            return true;
        }

        coords = default;
        return false;
    }

    private void SpawnAt(EntProtoId prototype, EntityCoordinates origin)
    {
        Spawn(prototype, origin);
    }
}
