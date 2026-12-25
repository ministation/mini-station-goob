// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server._Mini.Latejoin;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed class ContainerSpawnPointSystem : EntitySystem
{
    [Dependency] private readonly ContainerSystem _container = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly LateJoinSpawnSystem _lateJoinSpawns = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly StationSpawningSystem _stationSpawning = default!;

    private static readonly ProtoId<JobPrototype> GuildMaster = "AdventurerGuildMaster";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";
    private static readonly ProtoId<JobPrototype> WardenHelper = "WardenHelper";
    private static readonly ProtoId<JobPrototype> PirateCrew = "NFPirate";
    private static readonly ProtoId<JobPrototype> PirateFirstMate = "NFPirateFirstMate";
    private static readonly ProtoId<JobPrototype> PirateCaptain = "NFPirateCaptain";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawningEvent>(HandlePlayerSpawning, before: new []{ typeof(SpawnPointSystem) });
    }

    public void HandlePlayerSpawning(PlayerSpawningEvent args)
    {
        if (args.SpawnResult != null || args.PreventFallback)
            return;

        _proto.Resolve(args.Job, out var jobProto);

        // Non-humanoid job entities (station AI, cyborgs) cannot sleep in a cryo pod, so keep using
        // their own container spawners (e.g. the AI core).
        if (jobProto?.JobEntity != null)
        {
            TrySpawnInContainerSpawnPoint(args);
            return;
        }

        // Guild leaders use the trade mall's guild master marker, then its passenger markers,
        // on both spawn paths.
        if (args.Job == GuildMaster)
        {
            if (args.Player is { } leader)
                _lateJoinSpawns.Clear(leader.UserId);

            if (!TrySpawnAtAdventurerOutpost(args, GuildMaster) && !TrySpawnAtAdventurerOutpost(args))
                TrySpawnInCryoPod(args);
            return;
        }

        // A late-joining player who picked a station or an outpost skips the automatic outpost spawns.
        if (args.Player is { } player && _lateJoinSpawns.TryTake(player.UserId, out var spawnChoice))
        {
            if (spawnChoice != EntityUid.Invalid)
            {
                if (TrySpawnAtChosenOutpost(args, spawnChoice))
                    return;

                Log.Warning($"No compatible spawn points on outpost {ToPrettyString(spawnChoice)} for job {args.Job}; falling back to cryo pod.");
            }

            TrySpawnInCryoPod(args);
            return;
        }

        // Passengers may spawn at the adventurer outpost instead of a cryo pod.
        if (args.Job == Passenger && TrySpawnAtAdventurerOutpost(args))
            return;

        // Pilots and warden helpers spawn at the security outpost when the station has one.
        if ((args.Job == Pilot || args.Job == WardenHelper) && TrySpawnAtSecurityOutpost(args))
            return;

        // Pirate crew spawn at the pirate outpost when the station has one.
        if ((args.Job == PirateCrew || args.Job == PirateFirstMate || args.Job == PirateCaptain) &&
            TrySpawnAtPirateOutpost(args))
            return;

        // Mini: everybody spawns in a cryo pod when the station has any, regardless of spawn preference.
        TrySpawnInCryoPod(args);
    }

    private bool TrySpawnAtChosenOutpost(PlayerSpawningEvent args, EntityUid outpost)
    {
        if (TerminatingOrDeleted(outpost) || !HasComp<LateJoinOutpostComponent>(outpost))
            return false;

        var possiblePositions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

        while (query.MoveNext(out _, out var spawnPoint, out var xform))
        {
            if (xform.GridUid != outpost || spawnPoint.SpawnType == SpawnPointType.Observer)
                continue;

            if (spawnPoint.Job is { } job && job != args.Job)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count == 0)
            return false;

        var station = args.Station;
        if (TryComp<StationMemberComponent>(outpost, out var member) && member.Station != EntityUid.Invalid)
            station = member.Station;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            _random.Pick(possiblePositions),
            args.Job,
            args.HumanoidCharacterProfile,
            station);
        return true;
    }

    private bool TrySpawnAtAdventurerOutpost(PlayerSpawningEvent args, ProtoId<JobPrototype>? spawnJob = null)
    {
        if (args.Station is not { Valid: true } station)
            return false;

        var possiblePositions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType != SpawnPointType.Job)
                continue;

            if (spawnJob is { } requiredJob)
            {
                if (spawnPoint.Job != requiredJob)
                    continue;
            }
            else if (spawnPoint.Job is { } job && job != Passenger)
            {
                continue;
            }

            if (xform.GridUid is not { } gridUid || !HasComp<AdventurerOutpostComponent>(gridUid))
                continue;

            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count == 0 || (args.Job == Passenger && !_random.Prob(0.5f)))
            return false;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            _random.Pick(possiblePositions),
            args.Job,
            args.HumanoidCharacterProfile,
            station);
        return true;
    }

    private bool TrySpawnAtSecurityOutpost(PlayerSpawningEvent args)
    {
        if (args.Station is not { Valid: true } station)
            return false;

        var possiblePositions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType != SpawnPointType.Job || spawnPoint.Job != args.Job)
                continue;

            if (xform.GridUid is not { } gridUid || !HasComp<SecurityOutpostComponent>(gridUid))
                continue;

            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count == 0)
            return false;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            _random.Pick(possiblePositions),
            args.Job,
            args.HumanoidCharacterProfile,
            station);
        return true;
    }

    private bool TrySpawnAtPirateOutpost(PlayerSpawningEvent args)
    {
        if (args.Station is not { Valid: true } station)
            return false;

        var possiblePositions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType != SpawnPointType.Job || spawnPoint.Job != args.Job)
                continue;

            if (xform.GridUid is not { } gridUid || !HasComp<PirateOutpostComponent>(gridUid))
                continue;

            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count == 0)
            return false;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            _random.Pick(possiblePositions),
            args.Job,
            args.HumanoidCharacterProfile,
            station);
        return true;
    }

    private void TrySpawnInContainerSpawnPoint(PlayerSpawningEvent args)
    {
        var query = EntityQueryEnumerator<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>();
        var possibleContainers = new List<Entity<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var container, out var xform))
        {
            // Cryo pods are handled by TrySpawnInCryoPod.
            if (HasComp<CryostorageComponent>(uid))
                continue;

            if (args.Station != null && _station.GetOwningStation(uid, xform) != args.Station)
                continue;

            if (IsSpawnPointCompatible(spawnPoint, args.Job))
                possibleContainers.Add((uid, spawnPoint, container, xform));
        }

        if (possibleContainers.Count == 0)
            return;

        // we just need some default coords so we can spawn the player entity.
        var baseCoords = possibleContainers[0].Comp3.Coordinates;

        args.SpawnResult = _stationSpawning.SpawnPlayerMob(
            baseCoords,
            args.Job,
            args.HumanoidCharacterProfile,
            args.Station);

        _random.Shuffle(possibleContainers);
        foreach (var (uid, spawnPoint, manager, xform) in possibleContainers)
        {
            if (!_container.TryGetContainer(uid, spawnPoint.ContainerId, out var container, manager))
                continue;

            if (!_container.Insert(args.SpawnResult.Value, container, containerXform: xform))
                continue;

            var ev = new ContainerSpawnEvent(args.SpawnResult.Value);
            RaiseLocalEvent(uid, ref ev);

            return;
        }

        Del(args.SpawnResult);
        args.SpawnResult = null;
    }

    /// <summary>
    /// Tries to spawn the player into a cryo pod. Also called by station job handlers (e.g. Typan)
    /// that run before this system, so <paramref name="stationOverride"/> selects the station when
    /// the event does not carry it.
    /// </summary>
    public void TrySpawnInCryoPod(PlayerSpawningEvent args, EntityUid? stationOverride = null)
    {
        // Non-humanoid job entities (station AI, cyborgs) cannot sleep in a cryo pod.
        _proto.Resolve(args.Job, out var jobProto);
        if (jobProto?.JobEntity != null)
            return;

        var station = stationOverride ?? args.Station;
        var allCryo = new List<Entity<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>>();
        var query = EntityQueryEnumerator<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var container, out var xform))
        {
            if (!HasComp<CryostorageComponent>(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (station != null && _station.GetOwningStation(uid, xform) != station)
                continue;

            allCryo.Add((uid, spawnPoint, container, xform));
        }

        if (allCryo.Count == 0)
            return; // No cryo spawners on this station: normal spawn points handle it.

        var runLevel = _gameTicker.RunLevel;
        var possible = new List<Entity<ContainerSpawnPointComponent, ContainerManagerComponent, TransformComponent>>();
        foreach (var pod in allCryo)
        {
            if (IsSpawnPointCompatible(pod.Comp1, args.Job, runLevel))
                possible.Add(pod);
        }

        // Some maps only have latejoin cryo pods; still use them for roundstart instead of falling back.
        if (possible.Count == 0 && runLevel != GameRunLevel.InRound)
        {
            foreach (var pod in allCryo)
            {
                if (IsSpawnPointCompatible(pod.Comp1, args.Job, GameRunLevel.InRound))
                    possible.Add(pod);
            }
        }

        if (possible.Count == 0)
        {
            Log.Warning($"Cryo spawners on station {ToPrettyString(station)} are not compatible with job {args.Job}; falling back to regular spawn points.");
            return;
        }

        _random.Shuffle(possible);

        // Prefer a free pod, then fall back to an occupied one: the storage container holds multiple players.
        foreach (var emptyOnly in new[] { true, false })
        {
            foreach (var pod in possible)
            {
                if (!_container.TryGetContainer(pod.Comp1.Owner, pod.Comp1.ContainerId, out var container, pod.Comp2) ||
                    !TryComp<CryostorageComponent>(pod.Comp1.Owner, out var cryo))
                    continue;

                if (emptyOnly && (container.Count > 0 || cryo.StoredPlayers.Count > 0))
                    continue;

                if (TrySpawnInPod(args, station, pod.Comp1.Owner, pod.Comp3, container))
                    return;

                // Cryostorage rejected the mob; another pod would reject it as well.
                Log.Warning($"Cryostorage rejected spawn for job {args.Job} on station {ToPrettyString(station)}; falling back to regular spawn points.");
                return;
            }
        }

        Log.Warning($"No usable cryo pod on station {ToPrettyString(station)} for job {args.Job}; falling back to regular spawn points.");
    }

    private bool TrySpawnInPod(
        PlayerSpawningEvent args,
        EntityUid? station,
        EntityUid pod,
        TransformComponent xform,
        BaseContainer container)
    {
        var mob = _stationSpawning.SpawnPlayerMob(
            xform.Coordinates,
            args.Job,
            args.HumanoidCharacterProfile,
            station);

        if (!_container.Insert(mob, container, containerXform: xform))
        {
            Del(mob);
            return false;
        }

        args.SpawnResult = mob;
        var ev = new ContainerSpawnEvent(mob);
        RaiseLocalEvent(pod, ref ev);
        return true;
    }

    private bool IsSpawnPointCompatible(ContainerSpawnPointComponent spawnPoint, ProtoId<JobPrototype>? job)
    {
        return IsSpawnPointCompatible(spawnPoint, job, _gameTicker.RunLevel);
    }

    private static bool IsSpawnPointCompatible(ContainerSpawnPointComponent spawnPoint, ProtoId<JobPrototype>? job, GameRunLevel runLevel)
    {
        if (spawnPoint.SpawnType == SpawnPointType.Unset)
            return spawnPoint.Job == null || spawnPoint.Job == job;

        if (runLevel == GameRunLevel.InRound && spawnPoint.SpawnType == SpawnPointType.LateJoin)
            return spawnPoint.Job == null || spawnPoint.Job == job;

        if (runLevel != GameRunLevel.InRound && spawnPoint.SpawnType == SpawnPointType.Job)
            return spawnPoint.Job == null || spawnPoint.Job == job;

        return false;
    }
}

/// <summary>
/// Raised on a container when a player is spawned into it.
/// </summary>
[ByRefEvent]
public record struct ContainerSpawnEvent(EntityUid Player);
