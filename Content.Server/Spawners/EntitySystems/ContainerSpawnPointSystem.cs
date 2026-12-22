// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Roles;
using Content.Shared.SubFloor;
using Robust.Server.Containers;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Spawners.EntitySystems;

public sealed class ContainerSpawnPointSystem : EntitySystem
{
    [Dependency] private readonly ContainerSystem _container = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly StationSpawningSystem _stationSpawning = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    private const int MaxPodSearchRadius = 16;
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawningEvent>(HandlePlayerSpawning, before: new []{ typeof(SpawnPointSystem) });
        SubscribeLocalEvent<TemporaryCryoPodComponent, EntRemovedFromContainerMessage>(OnTemporaryCryoRemoved);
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

        // Passengers may spawn at the adventurer outpost instead of a cryo pod.
        if (args.Job == Passenger && TrySpawnAtAdventurerOutpost(args))
            return;

        // Mini: everybody spawns in a cryo pod when the station has any, regardless of spawn preference.
        TrySpawnInCryoPod(args);
    }

    private bool TrySpawnAtAdventurerOutpost(PlayerSpawningEvent args)
    {
        if (args.Station is not { Valid: true } station)
            return false;

        var possiblePositions = new List<EntityCoordinates>();
        var query = EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var spawnPoint, out var xform))
        {
            if (spawnPoint.SpawnType != SpawnPointType.Job ||
                (spawnPoint.Job is { } job && job != Passenger))
                continue;

            if (xform.GridUid is not { } gridUid || !HasComp<AdventurerOutpostComponent>(gridUid))
                continue;

            if (_station.GetOwningStation(uid, xform) != station)
                continue;

            possiblePositions.Add(xform.Coordinates);
        }

        if (possiblePositions.Count == 0 || !_random.Prob(0.5f))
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
            // Cryo pods are single-slot player spawners and are handled by TrySpawnInCryoPod.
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

        // Existing pods are single-slot; pick an empty one first.
        foreach (var pod in possible)
        {
            if (!_container.TryGetContainer(pod.Comp1.Owner, pod.Comp1.ContainerId, out var container, pod.Comp2))
                continue;

            if (container.Count > 0 ||
                !TryComp<CryostorageComponent>(pod.Comp1.Owner, out var cryo) ||
                cryo.StoredPlayers.Count > 0)
                continue;

            if (TrySpawnInPod(args, station, pod.Comp1.Owner, pod.Comp3, container))
                return;

            // Cryostorage rejected the mob; another pod would reject it as well.
            Log.Warning($"Cryostorage rejected spawn for job {args.Job} on station {ToPrettyString(station)}; falling back to regular spawn points.");
            return;
        }

        // All existing pods are occupied: spawn a temporary pod next to one of them.
        foreach (var anchor in possible)
        {
            if (!TryCreateTemporaryPod(anchor.Comp3, out var tempPod))
                continue;

            var tempSpawnPoint = Comp<ContainerSpawnPointComponent>(tempPod);
            var tempManager = Comp<ContainerManagerComponent>(tempPod);
            var tempXform = Transform(tempPod);
            if (!_container.TryGetContainer(tempPod, tempSpawnPoint.ContainerId, out var container, tempManager))
            {
                QueueDel(tempPod);
                continue;
            }

            if (TrySpawnInPod(args, station, tempPod, tempXform, container))
                return;

            QueueDel(tempPod);
            Log.Warning($"Cryostorage rejected spawn for job {args.Job} on station {ToPrettyString(station)}; falling back to regular spawn points.");
            return;
        }

        Log.Warning($"No free floor tile near a cryo pod on station {ToPrettyString(station)} for job {args.Job}; falling back to regular spawn points.");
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

    private bool TryCreateTemporaryPod(TransformComponent anchorXform, out EntityUid pod)
    {
        pod = default;

        if (anchorXform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return false;

        if (!TryComp<MetaDataComponent>(anchorXform.Owner, out var meta) || meta.EntityPrototype == null)
            return false;

        var origin = _map.TileIndicesFor(gridUid, grid, anchorXform.Coordinates);
        if (!TryFindFreeTile(gridUid, grid, origin, out var tile))
            return false;

        var coords = _map.GridTileToLocal(gridUid, grid, tile);
        // Same prototype as the anchor keeps the station's pod flavor (e.g. Typan pods keep Typan access).
        pod = Spawn(meta.EntityPrototype.ID, coords);
        EnsureComp<TemporaryCryoPodComponent>(pod);
        return true;
    }

    private bool TryFindFreeTile(EntityUid gridUid, MapGridComponent grid, Vector2i origin, out Vector2i tile)
    {
        for (var radius = 1; radius <= MaxPodSearchRadius; radius++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Abs(dx) != radius && Math.Abs(dy) != radius)
                        continue;

                    var candidate = origin + new Vector2i(dx, dy);
                    if (!IsFreeFloorTile(gridUid, grid, candidate))
                        continue;

                    tile = candidate;
                    return true;
                }
            }
        }

        tile = default;
        return false;
    }

    private bool IsFreeFloorTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        if (!_map.TryGetTileRef(gridUid, grid, indices, out var tileRef))
            return false;

        if (tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
            return false;

        if (_turf.IsTileBlocked(tileRef, CollisionGroup.MobMask))
            return false;

        var anchored = _map.GetAnchoredEntities((gridUid, grid), indices);
        while (anchored.MoveNext(out var ent))
        {
            if (IsBlockingAnchoredEntity(ent.Value))
                return false;
        }

        return true;
    }

    private bool IsBlockingAnchoredEntity(EntityUid uid)
    {
        // Cables, pipes and vents live under the floor and do not occupy floor space.
        if (HasComp<SubFloorHideComponent>(uid))
            return false;

        // Map markers (AtmosFix, spawn markers) have no fixtures and never block placement.
        if (!TryComp<FixturesComponent>(uid, out var fixtures) || fixtures.Fixtures.Count == 0)
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard)
                return true;
        }

        return false;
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

    private void OnTemporaryCryoRemoved(Entity<TemporaryCryoPodComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TerminatingOrDeleted(ent.Owner))
            return;

        if (!TryComp<CryostorageComponent>(ent, out var cryo) || args.Container.ID != cryo.ContainerId)
            return;

        // Entering cryostorage moves a disconnected body to the paused map before recording it in
        // StoredPlayers. Keep the pod then so the player can reconnect into it later.
        if (!TerminatingOrDeleted(args.Entity) &&
            HasComp<CryostorageContainedComponent>(args.Entity) &&
            TryComp<TransformComponent>(args.Entity, out var mobXform) &&
            mobXform.GridUid == null)
            return;

        // StoredPlayers means the pod is still the home of a paused/reconnecting body, so keep it.
        if (args.Container.Count > 0 || cryo.StoredPlayers.Count > 0)
            return;

        QueueDel(ent);
    }
}

/// <summary>
/// Raised on a container when a player is spawned into it.
/// </summary>
[ByRefEvent]
public record struct ContainerSpawnEvent(EntityUid Player);
