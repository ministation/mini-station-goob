// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Pirates.Roles;
using Content.Server.Cargo.Components;
using Content.Server._NF.Pirate.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Shared.Cuffs.Components;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tiles;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Enforces the green zone: a pirate or Taipan shuttle crewed by hostiles gets a 120 second
/// warning and countdown, then a bluespace artillery strike hits that shuttle. Other shuttles
/// and station grids are never damaged by the strike.
/// </summary>
public sealed class SectorStrikeSystem : EntitySystem
{
    private const string PirateFactionId = "PirateFaction";
    private const string ArtillerySoundPath = "/Audio/_CorvaxGoob/Adminbuse/artillery.ogg";
    private const string WarningStartSoundPath = "/Audio/_CorvaxGoob/Machines/alarm_beep.ogg";
    private const string WarningBeepSoundPath = "/Audio/Machines/vessel_warning.ogg";
    // Same hull breaking as DemolitionCharge, with enough entity damage to kill the crew outright.
    private const string StrikeExplosionType = "BluespaceArtillery";
    private const float StrikeIntensity = 900f;
    private const float StrikeSlope = 8f;
    private const float StrikeMaxTileIntensity = 60f;
    private const float StrikePointSpacing = 5f;
    private const float StrikeSpan = 0.8f;
    private const int MaxStrikePoints = 32;
    private static readonly ProtoId<DepartmentPrototype> SecurityDepartment = "Security";
    private static readonly SoundPathSpecifier ArtillerySound = new(ArtillerySoundPath);
    private static readonly SoundPathSpecifier WarningStartSound = new(WarningStartSoundPath);
    private static readonly SoundPathSpecifier WarningBeepSound = new(WarningBeepSoundPath);

    // Console prototypes that identify a pre-placed pirate or Taipan shuttle without an explicit tag.
    private static readonly HashSet<string> PirateHullMarkers = new()
    {
        "ComputerShuttleAntag",
        "ComputerTabletopShuttleAntag",
    };

    private static readonly HashSet<string> TypanHullMarkers = new()
    {
        "SyndicateComputerShuttle",
        "SyndicateComputerIFF",
        "ComputerShuttleSyndie",
        "ComputerIFFSyndicate",
    };

    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly NpcFactionSystem _factions = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly RoleSystem _roles = default!;
    [Dependency] private readonly SectorExpeditionSystem _sector = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SectorZoneSystem _zone = default!;

    /// <summary>Warning countdown before the strike. Overridable in tests.</summary>
    public TimeSpan WarningDuration = TimeSpan.FromSeconds(120);

    /// <summary>How long before impact the artillery sound plays. Overridable in tests.</summary>
    public TimeSpan SoundLeadTime = TimeSpan.FromSeconds(5);

    /// <summary>How often the countdown beeps for players aboard the targeted shuttle. Overridable in tests.</summary>
    public TimeSpan WarningBeepInterval = TimeSpan.FromSeconds(10);

    /// <summary>How often shuttle candidates are rescanned. Overridable in tests.</summary>
    public TimeSpan ScanInterval = TimeSpan.FromSeconds(0.5);

    private readonly Dictionary<EntityUid, StrikeState> _active = new();
    private readonly HashSet<EntityUid> _nonHostileGrids = new();
    private readonly Dictionary<EntityUid, CrewCounts> _crewCounts = new();
    private TimeSpan _nextScan;

    private sealed class StrikeState
    {
        public TimeSpan Start;
        public TimeSpan NextBeep;
        public bool SoundPlayed;
        public int WarningSounds;
        public readonly HashSet<ICommonSession> Warned = new();
    }

    private struct CrewCounts
    {
        public int Hostile;
        public int Security;
    }

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundEndedEvent>(_ => ClearWarnings());
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _active.Clear();
            _nonHostileGrids.Clear();
            _nextScan = TimeSpan.Zero;
        });
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!_sector.IsSectorActive)
        {
            ClearWarnings();
            return;
        }

        if (_timing.CurTime < _nextScan)
            return;

        _nextScan = _timing.CurTime + ScanInterval;
        CollectCrewCounts(_crewCounts);

        var handled = new HashSet<EntityUid>();
        foreach (var (grid, counts) in _crewCounts)
        {
            if (counts.Hostile <= 0)
                continue;

            handled.Add(grid);
            if (!IsStrikeGrid(grid) || !TryGetHostileHull(grid) || !IsStrikeEligible(grid, counts) ||
                _zone.GetZone(grid) != SectorZoneKind.Green)
            {
                CancelWarning(grid);
                continue;
            }

            if (!_active.ContainsKey(grid))
                StartWarning(grid);

            AdvanceWarning(grid, _active[grid]);
        }

        foreach (var grid in _active.Keys.ToList())
        {
            if (!handled.Contains(grid))
                CancelWarning(grid);
        }

        if (_nonHostileGrids.Count > 128)
            _nonHostileGrids.RemoveWhere(uid => !Exists(uid) || TerminatingOrDeleted(uid));
    }

    /// <summary>
    /// Full target check for a single grid: hostile hull, hostile crew in control and no security crew veto.
    /// Does not check whether the grid is inside a green zone.
    /// </summary>
    public bool IsHostileShuttle(EntityUid grid)
    {
        if (!IsStrikeGrid(grid) || !TryGetHostileHull(grid))
            return false;

        return IsStrikeEligible(grid, CountCrewOnGrid(grid));
    }

    /// <summary>Reads the current warning state of a grid, mostly for tests and diagnostics.</summary>
    public bool TryGetWarning(EntityUid grid, out float remainingSeconds, out bool soundPlayed)
    {
        remainingSeconds = 0f;
        soundPlayed = false;
        if (!_active.TryGetValue(grid, out var state))
            return false;

        remainingSeconds = MathF.Max(0f, (float)(state.Start + WarningDuration - _timing.CurTime).TotalSeconds);
        soundPlayed = state.SoundPlayed;
        return true;
    }

    public int ActiveWarningCount => _active.Count;

    /// <summary>How many warning sounds have been played to the crew of a tracked grid.</summary>
    public int GetWarningSoundCount(EntityUid grid) =>
        _active.TryGetValue(grid, out var state) ? state.WarningSounds : 0;

    private void CollectCrewCounts(Dictionary<EntityUid, CrewCounts> result)
    {
        result.Clear();
        var strikeGrids = new Dictionary<EntityUid, bool>();
        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out var state, out _))
        {
            if (state.CurrentState != MobState.Alive || IsCuffed(uid) || !IsCrewMember(uid))
                continue;

            if (!TryGetGrid(uid, out var grid))
                continue;

            if (!strikeGrids.TryGetValue(grid, out var strikeGrid))
            {
                strikeGrid = IsStrikeGrid(grid);
                strikeGrids[grid] = strikeGrid;
            }

            if (!strikeGrid)
                continue;

            if (IsPirateCrew(uid) || IsTypanCrew(uid))
            {
                result.TryGetValue(grid, out var counts);
                counts.Hostile++;
                result[grid] = counts;
            }
            else if (IsSecurityStaff(uid))
            {
                result.TryGetValue(grid, out var counts);
                counts.Security++;
                result[grid] = counts;
            }
        }
    }

    private CrewCounts CountCrewOnGrid(EntityUid grid)
    {
        var counts = new CrewCounts();
        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var uid, out var state, out _))
        {
            if (state.CurrentState != MobState.Alive || IsCuffed(uid) || !IsCrewMember(uid) ||
                !IsOnGrid(uid, grid))
                continue;

            if (IsPirateCrew(uid) || IsTypanCrew(uid))
                counts.Hostile++;
            else if (IsSecurityStaff(uid))
                counts.Security++;
        }

        return counts;
    }

    private bool IsStrikeEligible(EntityUid grid, CrewCounts counts)
    {
        if (!IsStrikeGrid(grid))
            return false;

        // Hostile crew must outnumber free security staff; cuffed prisoners are ignored above.
        if (counts.Hostile <= 0 || counts.Hostile <= counts.Security)
            return false;

        // Any active pilot who is not pirate or Taipan vetoes the strike: a security officer who
        // confiscated a hostile shuttle or a civilian pilot flies it, not the pirates.
        var (hasPilot, allPilotsHostile) = CheckActivePilots(grid);
        if (!allPilotsHostile)
            return false;

        // Without a hostile pilot at the helm, any free security officer aboard vetoes the strike:
        // that is a confiscated hostile shuttle, not a pirate raid.
        if (!hasPilot && counts.Security > 0)
            return false;

        return true;
    }

    private (bool HasPilot, bool AllHostile) CheckActivePilots(EntityUid grid)
    {
        var hasPilot = false;
        var consoles = EntityQueryEnumerator<ShuttleConsoleComponent, TransformComponent>();
        while (consoles.MoveNext(out var console, out var consoleComp, out _))
        {
            if (!TryGetGrid(console, out var consoleGrid) || consoleGrid != grid)
                continue;

            foreach (var pilot in consoleComp.SubscribedPilots)
            {
                if (!Exists(pilot) || TerminatingOrDeleted(pilot) || IsCuffed(pilot))
                    continue;
                if (!TryComp<MobStateComponent>(pilot, out var pilotState) ||
                    pilotState.CurrentState != MobState.Alive)
                    continue;
                if (!IsOnGrid(pilot, grid))
                    continue;

                hasPilot = true;
                if (!IsPirateCrew(pilot) && !IsTypanCrew(pilot))
                    return (true, false);
            }
        }

        return (hasPilot, true);
    }

    /// <summary>
    /// A grid that may be hit at all: a player shuttle, not a station, outpost, trade post or
    /// emergency shuttle, and not currently in FTL transit.
    /// </summary>
    private bool IsStrikeGrid(EntityUid grid)
    {
        if (!Exists(grid) || TerminatingOrDeleted(grid))
            return false;
        if (!HasComp<ShuttleComponent>(grid) || !HasComp<MapGridComponent>(grid))
            return false;
        if (HasComp<FTLComponent>(grid))
            return false;
        if (HasComp<StationMemberComponent>(grid) || HasComp<ProtectedGridComponent>(grid) ||
            HasComp<PirateOutpostComponent>(grid) || HasComp<LateJoinOutpostComponent>(grid) ||
            HasComp<AdventurerOutpostComponent>(grid) || HasComp<TradeStationComponent>(grid) ||
            HasComp<EmergencyShuttleComponent>(grid))
            return false;

        // Station and outpost deflectors have ShuttleTier == 0 and a positive radius; player
        // shuttles either have no deflector or a shuttle-sized one with a positive tier.
        if (TryComp<SectorDeflectorComponent>(grid, out var shield) && shield.ShuttleTier <= 0 && shield.Radius > 0f)
            return false;

        return true;
    }

    /// <summary>
    /// Resolves whether the hull is a pirate or Taipan vessel. Explicit shipyard tags and shield
    /// flags win; otherwise pre-placed hostile consoles and flags are scanned once and cached.
    /// </summary>
    private bool TryGetHostileHull(EntityUid grid)
    {
        if (TryComp<SectorHostileShuttleComponent>(grid, out var hostile) && hostile.Hostile)
            return true;

        if (_nonHostileGrids.Contains(grid))
            return false;

        var pirate = false;
        var typan = false;
        var entities = EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (entities.MoveNext(out _, out var meta, out var xform))
        {
            if (xform.GridUid != grid)
                continue;
            var proto = meta.EntityPrototype?.ID;
            if (proto == null)
                continue;
            if (PirateHullMarkers.Contains(proto))
                pirate = true;
            if (TypanHullMarkers.Contains(proto))
                typan = true;
        }

        if (!pirate && !typan)
        {
            _nonHostileGrids.Add(grid);
            return false;
        }

        var marker = EnsureComp<SectorHostileShuttleComponent>(grid);
        marker.Pirate = pirate;
        marker.Typan = typan;
        return true;
    }

    private bool IsPirateCrew(EntityUid uid)
    {
        if (_sector.IsPirate(uid))
            return true;
        if (!Exists(uid))
            return false;
        if (HasComp<AutoPirateComponent>(uid) || HasComp<AutoPirateCaptainComponent>(uid) ||
            HasComp<AutoPirateFirstMateComponent>(uid))
            return true;
        if (_factions.IsMember(uid, PirateFactionId))
            return true;
        return _mind.TryGetMind(uid, out var mindId, out _) &&
               _roles.MindHasRole<PirateRoleComponent>(mindId);
    }

    private bool IsTypanCrew(EntityUid uid) => _sector.IsTypan(uid);

    // Pets and mindless NPCs must not count as crew, even if they share a faction.
    private bool IsCrewMember(EntityUid uid) =>
        HasComp<ActorComponent>(uid) ||
        _mind.TryGetMind(uid, out _, out _) ||
        HasComp<AutoPirateComponent>(uid) ||
        HasComp<AutoPirateCaptainComponent>(uid) ||
        HasComp<AutoPirateFirstMateComponent>(uid);

    private bool IsSecurityStaff(EntityUid uid)
    {
        if (!_mind.TryGetMind(uid, out var mindId, out _) ||
            !_jobs.MindTryGetJobId(mindId, out var jobId) || jobId is not { } job)
            return false;

        return _prototypes.TryIndex(SecurityDepartment, out var dept) && dept.Roles.Contains(job);
    }

    private bool IsCuffed(EntityUid uid) =>
        TryComp<CuffableComponent>(uid, out var cuffs) && cuffs.CuffedHandCount > 0;

    private bool IsOnGrid(EntityUid uid, EntityUid grid) =>
        Exists(uid) && TryGetGrid(uid, out var gridUid) && gridUid == grid;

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
            if (!TryComp(current, out TransformComponent? xform))
                break;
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

    private void StartWarning(EntityUid grid)
    {
        var state = new StrikeState
        {
            Start = _timing.CurTime,
            NextBeep = _timing.CurTime + WarningBeepInterval
        };
        _active[grid] = state;
        NotifyPlayers(grid, state);
        PlayWarningSound(state, WarningStartSound, AudioParams.Default.WithVolume(-4f));
    }

    private void AdvanceWarning(EntityUid grid, StrikeState state)
    {
        NotifyPlayers(grid, state);
        var remaining = state.Start + WarningDuration - _timing.CurTime;
        if (WarningBeepInterval > TimeSpan.Zero && !state.SoundPlayed && state.NextBeep <= _timing.CurTime)
        {
            PlayWarningSound(state, WarningBeepSound);
            state.NextBeep = _timing.CurTime + WarningBeepInterval;
        }

        if (!state.SoundPlayed && remaining <= SoundLeadTime)
        {
            state.SoundPlayed = true;
            _audio.PlayGlobal(ArtillerySound, Filter.Broadcast(), true);
        }

        if (remaining > TimeSpan.Zero)
            return;

        _active.Remove(grid);
        Strike(grid);
        NotifyCancel(state);
    }

    private void NotifyPlayers(EntityUid grid, StrikeState state)
    {
        var remaining = MathF.Max(0f, (float)(state.Start + WarningDuration - _timing.CurTime).TotalSeconds);
        foreach (var session in _player.Sessions)
        {
            var onGrid = session.AttachedEntity is { Valid: true } entity && IsOnGrid(entity, grid);
            if (onGrid)
            {
                if (state.Warned.Add(session))
                    RaiseNetworkEvent(new SectorStrikeWarningEvent(remaining), session);
                continue;
            }

            if (state.Warned.Remove(session))
                RaiseNetworkEvent(new SectorStrikeWarningEvent(0f), session);
        }
    }

    private void PlayWarningSound(StrikeState state, SoundSpecifier sound, AudioParams? audioParams = null)
    {
        if (state.Warned.Count == 0)
            return;

        foreach (var session in state.Warned)
            _audio.PlayGlobal(sound, session, audioParams);
        state.WarningSounds++;
    }

    private void NotifyCancel(StrikeState state)
    {
        foreach (var session in state.Warned)
            RaiseNetworkEvent(new SectorStrikeWarningEvent(0f), session);
        state.Warned.Clear();
    }

    private void CancelWarning(EntityUid grid)
    {
        if (!_active.Remove(grid, out var state))
            return;
        NotifyCancel(state);
    }

    private void ClearWarnings()
    {
        if (_active.Count == 0)
            return;
        foreach (var state in _active.Values)
            NotifyCancel(state);
        _active.Clear();
    }

    /// <summary>
    /// Queues a BSA strike on the target shuttle. The explosion is restricted to this grid, so
    /// the station, other shuttles and space entities are never damaged.
    /// </summary>
    private void Strike(EntityUid grid)
    {
        if (!TryComp(grid, out MapGridComponent? mapGrid) || !TryComp(grid, out TransformComponent? xform) ||
            xform.MapID == MapId.Nullspace)
            return;

        var points = BuildStrikePoints(mapGrid, xform);
        if (points.Count == 0)
            return;

        // The orbital strike overloads a shuttle deflector instead of being stopped by it.
        if (TryComp<SectorDeflectorComponent>(grid, out var shield) && shield.ShuttleTier > 0 && shield.IsActive)
        {
            shield.Health = 0f;
            shield.Broken = true;
            shield.RecoveryEnd = _timing.CurTime + TimeSpan.FromSeconds(SectorDeflectorComponent.ShuttleShieldRecoveryTime);
        }

        var allowed = new HashSet<EntityUid> { grid };
        foreach (var point in points)
        {
            _explosion.QueueExplosion(point, StrikeExplosionType, StrikeIntensity, StrikeSlope,
                StrikeMaxTileIntensity, null, allowedGrids: allowed);
        }

        Log.Info($"Sector BSA strike on {ToPrettyString(grid)} at {points[0]}.");
    }

    private List<MapCoordinates> BuildStrikePoints(MapGridComponent mapGrid, TransformComponent xform)
    {
        var aabb = mapGrid.LocalAABB;
        var result = new List<MapCoordinates>();

        // Impact the crew directly: sealed compartments and the gaps between the grid of blast points
        // would otherwise leave the very pirates the strike is aimed at untouched.
        var mobs = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (mobs.MoveNext(out var mob, out _, out var mobXform))
        {
            if (TerminatingOrDeleted(mob) || !TryGetGrid(mob, out var mobGrid) || mobGrid != xform.Owner)
                continue;

            result.Add(new MapCoordinates(_transform.GetWorldPosition(mobXform), xform.MapID));
        }

        if (aabb.Width <= 0f || aabb.Height <= 0f)
            return result;

        var matrix = _transform.GetWorldMatrix(xform);
        var cols = Math.Clamp((int) MathF.Ceiling(aabb.Width / StrikePointSpacing), 1, MaxStrikePoints);
        var rows = Math.Clamp((int) MathF.Ceiling(aabb.Height / StrikePointSpacing), 1, MaxStrikePoints);
        while (cols * rows > MaxStrikePoints)
        {
            if (cols >= rows && cols > 1)
                cols--;
            else if (rows > 1)
                rows--;
            else
                break;
        }

        result.EnsureCapacity(result.Count + cols * rows);
        for (var y = 0; y < rows; y++)
        {
            var ty = rows == 1 ? 0f : -0.5f + y / (float)(rows - 1);
            for (var x = 0; x < cols; x++)
            {
                var tx = cols == 1 ? 0f : -0.5f + x / (float)(cols - 1);
                var local = new Vector2(
                    aabb.Center.X + tx * aabb.Width * StrikeSpan,
                    aabb.Center.Y + ty * aabb.Height * StrikeSpan);
                result.Add(new MapCoordinates(Vector2.Transform(local, matrix), xform.MapID));
            }
        }

        return result;
    }
}
