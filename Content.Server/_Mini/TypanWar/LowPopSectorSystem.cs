// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server.Station.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Server._TT.AdditionalMap;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Low-population sector rules decided once before the round starts from online at map preload.
/// The chosen layout, job slots and shipyard restrictions stay fixed for the whole round.
/// Typan/Aspid and higher-tier outposts/jobs follow fixed pre-round online thresholds:
/// 26 - guild outpost and guild jobs, 27 - trade post, 28 - civilian pilots and lodge,
/// 29 - security outpost, above 30 - Typan/Aspid.
/// </summary>
public sealed class LowPopSectorSystem : EntitySystem
{
    public const int TypanMinOnline = 30;
    public const int LowPopMaxOnline = 25;
    private const string WarPresetId = "TypanStationWar";
    private const string SalvageJobId = "SalvageSpecialist";
    private const int LowPopUplinkBalance = 5;
    private static readonly ProtoId<CurrencyPrototype> UplinkCurrency = "FrontierUplinkCoin";
    private static readonly HashSet<string> LowPopUplinkIds = new()
    {
        "BaseSecurityUplinkRadioSheriff",
        "BaseSecurityUplinkRadioOfficer",
        "BaseSecurityUplinkRadioCadet",
        "BaseSecurityUplinkRadioWardenHelper",
    };

    private static readonly ProtoId<JobPrototype>[] GatedJobs =
    {
        "Passenger",
        "CivilianPilot",
        "AdventurerGuildMaster",
    };

    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly StationJobsSystem _stationJobs = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;

    private bool _lowPopRound;
    private int _roundOnline;

    public bool IsEnabledNow => _lowPopRound && _cfg.GetCVar(MiniCCVars.LowPopSectorEnabled);

    /// <summary>
    /// Round started at low online (up to LowPopMaxOnline) on a sector map outside the war preset.
    /// Fixed for the whole round by the pre-start online snapshot.
    /// </summary>
    public bool IsLowPopRound => IsEnabledNow && IsLowPopOnline(_roundOnline);

    public int RoundOnline => _roundOnline;

    public bool ShouldLoadTypan =>
        !_cfg.GetCVar(MiniCCVars.LowPopSectorEnabled) || IsWarPreset() || _players.PlayerCount > TypanMinOnline;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LoadingMapsEvent>(OnLoadingMaps);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
        SubscribeLocalEvent<StationDataComponent, StationPostInitEvent>(OnStationPostInit);
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        ApplyLowPopUplinkBalances();
    }

    /// <summary>
    /// Sets all combat security uplinks spawned for this round to 5 FUC in low-pop rounds.
    /// Runs on RoundStartedEvent, after starting gear is spawned. Normal rounds are untouched.
    /// </summary>
    public void ApplyLowPopUplinkBalances()
    {
        if (!IsLowPopRound)
            return;

        var query = EntityQueryEnumerator<StoreComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var protoId = MetaData(uid).EntityPrototype?.ID;
            if (protoId == null || !LowPopUplinkIds.Contains(protoId) || !comp.Balance.ContainsKey(UplinkCurrency))
                continue;

            comp.Balance[UplinkCurrency] = LowPopUplinkBalance;
            Dirty(uid, comp);
        }
    }

    private bool IsWarPreset() =>
        (_ticker.CurrentPreset?.ID ?? _ticker.Preset?.ID) == WarPresetId;

    private void OnLoadingMaps(LoadingMapsEvent ev)
    {
        // Sector rules apply to maps that otherwise get the supplemental Typan/Aspid station.
        _lowPopRound = !IsWarPreset() && ev.Maps.Count > 0 &&
                       _prototypes.TryIndex<AdditionalMapPrototype>(ev.Maps[0].ID, out _);
        _roundOnline = _players.PlayerCount;
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent ev)
    {
        _lowPopRound = false;
        _roundOnline = 0;
    }

    public static int GetJobUnlockOnline(string jobId) => jobId switch
    {
        "AdventurerGuildMaster" or "Passenger" => 26,
        "CivilianPilot" => 28,
        _ => 0,
    };

    public static bool IsLowPopOnline(int online) => online <= LowPopMaxOnline;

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

    public float GetCurrentWrecksScale() => IsEnabledNow ? GetWrecksScale(_roundOnline) : 1f;

    public bool IsGridSpawnGroupAllowed(string groupKey, out float countScale)
    {
        if (!IsEnabledNow)
        {
            countScale = 1f;
            return true;
        }

        countScale = groupKey == "wrecks" ? GetWrecksScale(_roundOnline) : 1f;
        return IsGroupUnlocked(groupKey, _roundOnline);
    }

    public bool IsShipyardRestricted(ShipyardConsoleComponent console, string? jobId)
    {
        return IsLowPopRound &&
               !console.Telecrystals &&
               !console.Groups.Contains(VesselGroup.BlackMarket) &&
               jobId != SalvageJobId;
    }

    private void OnStationPostInit(Entity<StationDataComponent> ent, ref StationPostInitEvent args)
    {
        if (!IsEnabledNow || !TryComp<StationJobsComponent>(ent.Owner, out _))
            return;

        foreach (var job in GatedJobs)
        {
            if (_roundOnline < GetJobUnlockOnline(job.Id))
                _stationJobs.LockJobSlots(ent.Owner, job.Id);
        }
    }
}
