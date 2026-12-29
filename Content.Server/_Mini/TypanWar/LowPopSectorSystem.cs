// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server.Shuttles.Systems;
using Content.Server._TT.AdditionalMap;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Maps;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Low-population sector layout and job gates. At 25 or fewer players only the main NT station
/// and the pirate cove are present, and sectors start with fewer wrecks. Above 25 online outposts
/// and jobs unlock progressively; Typan/Aspid is added only above 30 online. Nothing is despawned
/// or re-locked mid-round when online dips back down.
/// </summary>
public sealed class LowPopSectorSystem : EntitySystem
{
    public const int TypanMinOnline = 30;
    private const string WarPresetId = "TypanStationWar";
    private const string SalvageJobId = "SalvageSpecialist";

    private static readonly ProtoId<JobPrototype>[] GatedJobs =
    {
        "Passenger",
        "CivilianPilot",
        "AdventurerGuildMaster",
    };

    private static readonly string[] ProgressiveGroups =
    {
        "adventurer_trade",
        "trade",
        "mining",
        "expedition_lodge",
        "ruins",
        "security_outpost",
    };

    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly StationJobsSystem _stationJobs = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private bool _lowPopRound;
    private float _checkTimer;
    private readonly Dictionary<EntityUid, Dictionary<string, int[]>> _lockedJobs = new();
    private readonly HashSet<(EntityUid Station, string Group)> _spawnedGroups = new();

    public bool IsEnabledNow => _lowPopRound && _cfg.GetCVar(MiniCCVars.LowPopSectorEnabled);
    public int Online => _players.PlayerCount;

    public bool ShouldLoadTypan =>
        !_cfg.GetCVar(MiniCCVars.LowPopSectorEnabled) || IsWarPreset() || Online > TypanMinOnline;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LoadingMapsEvent>(OnLoadingMaps);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        SubscribeLocalEvent<StationDataComponent, StationPostInitEvent>(OnStationPostInit);
    }

    private bool IsWarPreset() =>
        (_ticker.CurrentPreset?.ID ?? _ticker.Preset?.ID) == WarPresetId;

    private void OnLoadingMaps(LoadingMapsEvent ev)
    {
        // Sector rules apply to maps that otherwise get the supplemental Typan/Aspid station.
        _lowPopRound = !IsWarPreset() && ev.Maps.Count > 0 &&
                       _prototypes.TryIndex<AdditionalMapPrototype>(ev.Maps[0].ID, out _);
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent ev)
    {
        _lowPopRound = false;
        ClearTracking();
    }

    private void ClearTracking()
    {
        _lockedJobs.Clear();
        _spawnedGroups.Clear();
        _checkTimer = 0f;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!IsEnabledNow || _ticker.RunLevel != GameRunLevel.InRound)
            return;

        _checkTimer += frameTime;
        if (_checkTimer < 5f)
            return;

        _checkTimer = 0f;
        ApplyProgression();
    }

    public static int GetJobUnlockOnline(string jobId) => jobId switch
    {
        "AdventurerGuildMaster" or "Passenger" => 26,
        "CivilianPilot" => 28,
        _ => 0,
    };

    public static bool IsGroupUnlocked(string groupKey, int online) => groupKey switch
    {
        "adventurer_trade" => online >= 26,
        "trade" or "mining" => online >= 27,
        "expedition_lodge" or "ruins" => online >= 28,
        "security_outpost" => online >= 29,
        _ => true,
    };

    public static float GetWrecksScale(int online) =>
        online >= 29 ? 1f : online >= 26 ? 0.5f : 0.25f;

    public float GetCurrentWrecksScale() => IsEnabledNow ? GetWrecksScale(Online) : 1f;

    public bool IsGridSpawnGroupAllowed(string groupKey, out float countScale)
    {
        if (!IsEnabledNow)
        {
            countScale = 1f;
            return true;
        }

        countScale = groupKey == "wrecks" ? GetWrecksScale(Online) : 1f;
        return IsGroupUnlocked(groupKey, Online);
    }

    public void NotifyGridSpawnGroupSpawned(EntityUid station, string groupKey)
    {
        _spawnedGroups.Add((station, groupKey));
    }

    public bool IsShipyardRestricted(ShipyardConsoleComponent console, string? jobId)
    {
        return IsEnabledNow &&
               Online <= 25 &&
               !console.Telecrystals &&
               !console.Groups.Contains(VesselGroup.BlackMarket) &&
               jobId != SalvageJobId;
    }

    private void OnStationPostInit(Entity<StationDataComponent> ent, ref StationPostInitEvent args)
    {
        if (!IsEnabledNow || !TryComp<StationJobsComponent>(ent.Owner, out var jobs))
            return;

        foreach (var job in GatedJobs)
        {
            if (Online < GetJobUnlockOnline(job.Id))
                LockJob(ent.Owner, jobs, job.Id);
        }
    }

    private void LockJob(EntityUid station, StationJobsComponent jobs, string jobId)
    {
        var original = _stationJobs.GetJobSlotConfig(station, jobId);
        if (original == null)
            return;

        if (!_lockedJobs.TryGetValue(station, out var byJob))
            _lockedJobs[station] = byJob = new Dictionary<string, int[]>();

        if (byJob.ContainsKey(jobId))
            return;

        byJob[jobId] = original;
        _stationJobs.SetJobSlotConfig(station, jobId, 0, 0);
    }

    private void UnlockJob(EntityUid station, StationJobsComponent jobs, string jobId)
    {
        if (!_lockedJobs.TryGetValue(station, out var byJob) || !byJob.TryGetValue(jobId, out var original))
            return;

        byJob.Remove(jobId);
        if (byJob.Count == 0)
            _lockedJobs.Remove(station);

        _stationJobs.SetJobSlotConfig(station, jobId, original[0], original[1]);
    }

    /// <summary>
    /// Unlocks newly earned job slots, spawns newly unlocked outpost groups once, and loads
    /// Typan/Aspid when online exceeds 30. Called periodically in-round.
    /// </summary>
    public void ApplyProgression()
    {
        if (!IsEnabledNow)
            return;

        var sector = EntityManager.System<SectorExpeditionSystem>();
        if (!sector.TryGetNtStation(out var ntStation))
            return;

        if (TryComp<StationJobsComponent>(ntStation, out var jobs))
        {
            foreach (var job in GatedJobs)
            {
                if (Online < GetJobUnlockOnline(job.Id))
                    LockJob(ntStation, jobs, job.Id);
                else
                    UnlockJob(ntStation, jobs, job.Id);
            }
        }

        var spawnedAny = false;
        foreach (var key in ProgressiveGroups)
        {
            if (!IsGroupUnlocked(key, Online) || _spawnedGroups.Contains((ntStation, key)))
                continue;

            _spawnedGroups.Add((ntStation, key));
            var count = _shuttle.SpawnNamedGridSpawnGroup(ntStation, key);
            spawnedAny |= count > 0;
            Log.Info($"Low-pop sector: spawned unlocked group '{key}' ({count} grid(s)) at {Online} online.");
        }

        if (spawnedAny)
            sector.RefreshNtSectorGrids(ntStation);

        if (Online > TypanMinOnline)
            sector.TrySpawnTypanMidround();
    }
}
