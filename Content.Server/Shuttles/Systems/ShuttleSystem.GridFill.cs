// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Mini.TypanWar;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Events;
using Content.Shared.CCVar;
using Content.Shared.Procedural;
using Content.Shared.Procedural.DungeonGenerators;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Collections;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using Timer = Robust.Shared.Timing.Timer;

namespace Content.Server.Shuttles.Systems;

public sealed partial class ShuttleSystem
{
    // A grid parked on the station map during preload (cargo shuttle, salvage or trade station)
    // can cover an escape pod's docking spot, so retry for a while in case it moves away.
    private const int GridFillDockRetries = 10;
    private static readonly TimeSpan GridFillDockRetryDelay = TimeSpan.FromSeconds(20);
    private const int OutpostPlacementAttempts = 256;

    [Dependency] private readonly AtmosphereSystem _atmosphere = default!;

    private void InitializeGridFills()
    {
        SubscribeLocalEvent<GridSpawnComponent, StationPostInitEvent>(OnGridSpawnPostInit);
        SubscribeLocalEvent<StationCargoShuttleComponent, StationPostInitEvent>(OnCargoSpawnPostInit);

        SubscribeLocalEvent<GridFillComponent, MapInitEvent>(OnGridFillMapInit);

        Subs.CVar(_cfg, CCVars.GridFill, OnGridFillChange);
    }

    private void OnGridFillChange(bool obj)
    {
        // If you're doing this on live then god help you,
        if (obj)
        {
            var query = AllEntityQuery<GridSpawnComponent>();

            while (query.MoveNext(out var uid, out var comp))
            {
                GridSpawns(uid, comp);
            }

            var cargoQuery = AllEntityQuery<StationCargoShuttleComponent>();

            while (cargoQuery.MoveNext(out var uid, out var comp))
            {
                CargoSpawn(uid, comp);
            }
        }
    }

    private void OnGridSpawnPostInit(EntityUid uid, GridSpawnComponent component, ref StationPostInitEvent args)
    {
        GridSpawns(uid, component);
    }

    private void OnCargoSpawnPostInit(EntityUid uid, StationCargoShuttleComponent component, ref StationPostInitEvent args)
    {
        CargoSpawn(uid, component);
    }

    private void CargoSpawn(EntityUid uid, StationCargoShuttleComponent component)
    {
        if (!_cfg.GetCVar(CCVars.GridFill))
            return;

        var targetGrid = _station.GetLargestGrid(uid);

        if (targetGrid == null)
            return;

        _mapSystem.CreateMap(out var mapId);

        if (_loader.TryLoadGrid(mapId, component.Path, out var ent))
        {
            var moved = false;

            if (HasComp<ShuttleComponent>(ent))
                moved = TryFTLProximity(ent.Value, targetGrid.Value);

            // If proximity FTL fails (crowded maps like Aspid with preplaced guest grids),
            // still reparent onto the station map before the temporary map is deleted.
            if (!moved)
            {
                var targetXform = Transform(targetGrid.Value);
                if (targetXform.MapUid != null)
                {
                    var fallback = new EntityCoordinates(targetGrid.Value, new Vector2(64f, 0f));
                    _transform.SetCoordinates(ent.Value, fallback);
                    moved = true;
                    Log.Warning($"Cargo shuttle FTL proximity failed for {ToPrettyString(uid)}; placed via fallback offset.");
                }
            }

            if (moved)
                _station.AddGridToStation(uid, ent.Value);
            else
                Log.Error($"Failed to place cargo shuttle for {ToPrettyString(uid)} from {component.Path}");
        }

        _mapSystem.DeleteMap(mapId);
    }

    private bool TryDungeonSpawn(Entity<MapGridComponent?> targetGrid, DungeonSpawnGroup group, out EntityUid spawned)
    {
        spawned = EntityUid.Invalid;

        if (!_gridQuery.Resolve(targetGrid.Owner, ref targetGrid.Comp))
        {
            return false;
        }

        var dungeonProtoId = _random.Pick(group.Protos);

        if (!_protoManager.Resolve(dungeonProtoId, out var dungeonProto))
        {
            return false;
        }

        var targetPhysics = _physicsQuery.Comp(targetGrid);
        var spawnCoords = new EntityCoordinates(targetGrid, targetPhysics.LocalCenter);
        var spawnDistance = 0f;

        if (group.MinimumDistance > 0f)
        {
            var distancePadding = MathF.Max(targetGrid.Comp.LocalAABB.Width, targetGrid.Comp.LocalAABB.Height);
            var direction = _random.NextAngle().ToVec();
            spawnDistance = _random.NextFloat(group.MinimumDistance, group.MaximumDistance);
            spawnCoords = spawnCoords.Offset(direction * (distancePadding + spawnDistance));
        }

        var tileCapScale = GetTileCapScale(group, spawnDistance);
        var dungeonConfig = tileCapScale == 1f ? dungeonProto : ScaleDungeonConfig(dungeonProto, tileCapScale);

        _mapSystem.CreateMap(out var mapId);

        var spawnedGrid = _mapSystem.CreateGridEntity(mapId);

        _transform.SetMapCoordinates(spawnedGrid, new MapCoordinates(Vector2.Zero, mapId));
        _dungeon.GenerateDungeon(dungeonConfig, spawnedGrid.Owner, spawnedGrid.Comp, Vector2i.Zero, _random.Next(), spawnCoords);

        spawned = spawnedGrid.Owner;
        _metadata.SetEntityName(spawned, Loc.GetString("grid-default-name"));
        return true;
    }

    /// <summary>
    /// Spawns dungeon debris from <paramref name="group"/> around <paramref name="targetGrid"/> on its current map.
    /// </summary>
    public int SpawnDungeonGroupAround(EntityUid targetGrid, DungeonSpawnGroup group, float countScale = 1f)
    {
        if (!_cfg.GetCVar(CCVars.GridFill))
            return 0;

        var count = _random.Next(group.MinCount, group.MaxCount + 1);
        if (countScale < 1f)
            count = Math.Max(group.MinCount > 0 ? 1 : 0, (int)MathF.Round(count * countScale));

        var spawnedCount = 0;
        for (var i = 0; i < count; i++)
        {
            if (!TryDungeonSpawn(targetGrid, group, out var spawned))
                continue;

            FinalizeGridSpawn(spawned, null, group);
            spawnedCount++;
        }

        return spawnedCount;
    }

    /// <summary>
    /// Linearly interpolates the tile cap scale between the group's minimum and maximum spawn distance.
    /// </summary>
    public static float GetTileCapScale(DungeonSpawnGroup group, float distance)
    {
        if (group.MaximumDistance <= group.MinimumDistance)
            return group.TileCapScaleAtMin;

        var progress = Math.Clamp((distance - group.MinimumDistance) / (group.MaximumDistance - group.MinimumDistance), 0f, 1f);
        return group.TileCapScaleAtMin + (group.TileCapScaleAtMax - group.TileCapScaleAtMin) * progress;
    }

    /// <summary>
    /// Copies a dungeon config and scales NoiseDunGen tile caps without touching the source prototype.
    /// </summary>
    public static DungeonConfig ScaleDungeonConfig(DungeonConfig config, float scale)
    {
        var scaled = new DungeonConfig
        {
            Layers = new List<IDunGenLayer>(config.Layers.Count),
            ReserveTiles = config.ReserveTiles,
            MinCount = config.MinCount,
            MaxCount = config.MaxCount,
            MinOffset = config.MinOffset,
            MaxOffset = config.MaxOffset,
        };

        foreach (var layer in config.Layers)
        {
            if (layer is NoiseDunGen noise)
            {
                scaled.Layers.Add(new NoiseDunGen
                {
                    Iterations = noise.Iterations,
                    TileCap = Math.Max(1, (int) MathF.Round(noise.TileCap * scale)),
                    CapStd = noise.CapStd * scale,
                    Layers = new List<NoiseDunGenLayer>(noise.Layers),
                });
            }
            else
            {
                scaled.Layers.Add(layer);
            }
        }

        return scaled;
    }

    private bool TryGridSpawn(EntityUid targetGrid, EntityUid stationUid, MapId mapId, GridSpawnGroup group, out EntityUid spawned)
    {
        spawned = EntityUid.Invalid;

        if (group.Paths.Count == 0)
        {
            Log.Error($"Found no paths for GridSpawn");
            return false;
        }

        var paths = new ValueList<ResPath>();

        // Round-robin so we try to avoid dupes where possible.
        if (paths.Count == 0)
        {
            paths.AddRange(group.Paths);
            _random.Shuffle(paths);
        }

        var path = paths[^1];
        paths.RemoveAt(paths.Count - 1);

        if (_loader.TryLoadGrid(mapId, path, out var grid))
        {
            if (HasComp<ShuttleComponent>(grid))
            {
                if (group.MinimumDistance > 0f)
                {
                    if (!TryPlaceOutpostAroundStation(grid.Value, targetGrid, group.MinimumDistance, group.MaximumDistance))
                    {
                        var minOffset = MathF.Max(0f, group.MinimumDistance);
                        var maxOffset = MathF.Max(group.MaximumDistance, minOffset + 1f);
                        TryFTLProximity(grid.Value, targetGrid, minOffset: minOffset, maxOffset: maxOffset, searchOffset: MathF.Min(maxOffset, 32f));
                    }
                }
                else
                {
                    TryFTLProximity(grid.Value, targetGrid);
                }
            }

            if (group.NameGrid)
            {
                var name = path.FilenameWithoutExtension;
                _metadata.SetEntityName(grid.Value, name);
            }

            spawned = grid.Value;
            return true;
        }

        Log.Error($"Error loading gridspawn for {ToPrettyString(stationUid)} / {path}");
        return false;
    }

    /// <summary>
    /// Places an outpost around the station so its center is between the configured min and max distance
    /// from the station and it keeps at least that minimum clear distance from every other grid on the map.
    /// </summary>
    private bool TryPlaceOutpostAroundStation(EntityUid grid, EntityUid targetGrid, float minDistance, float maxDistance)
    {
        if (!TryComp<MapGridComponent>(grid, out var gridComp) ||
            !TryComp<MapGridComponent>(targetGrid, out var targetGridComp) ||
            !TryComp<TransformComponent>(grid, out var gridXform) ||
            !TryComp<TransformComponent>(targetGrid, out var targetXform) ||
            targetXform.MapUid is not { } mapUid)
            return false;

        var mapId = targetXform.MapID;
        var stationCenter = _transform.GetWorldMatrix(targetXform).TransformBox(targetGridComp.LocalAABB).Center;

        var occupied = new List<Box2>();
        foreach (var other in _mapSystem.GetAllGrids(mapId))
        {
            if (other.Owner == grid || !TryComp<TransformComponent>(other.Owner, out var otherXform))
                continue;

            occupied.Add(_transform.GetWorldMatrix(otherXform).TransformBox(other.Comp.LocalAABB));
        }

        var localAABB = gridComp.LocalAABB;
        var localCenter = localAABB.Center;
        var half = new Vector2(localAABB.Width, localAABB.Height) / 2f;
        var angle = _random.NextAngle();
        var rotatedHalf = RotatedHalfExtents(half, angle);

        for (var attempt = 0; attempt < OutpostPlacementAttempts; attempt++)
        {
            var offsetAngle = _random.NextAngle();
            var distance = _random.NextFloat(minDistance, maxDistance);
            var candidate = stationCenter + offsetAngle.RotateVec(new Vector2(distance, 0f));
            var candidateBox = new Box2(candidate - rotatedHalf, candidate + rotatedHalf);

            var valid = true;
            foreach (var box in occupied)
            {
                if (BoxGap(candidateBox, box) < minDistance)
                {
                    valid = false;
                    break;
                }
            }

            if (!valid)
                continue;

            // Place the grid so its AABB center lands on the candidate spot.
            var origin = candidate - angle.RotateVec(localCenter);
            _transform.SetCoordinates(grid, gridXform, new EntityCoordinates(mapUid, origin), rotation: angle);
            return true;
        }

        return false;
    }

    private static Vector2 RotatedHalfExtents(Vector2 half, Angle angle)
    {
        var a = angle.RotateVec(new Vector2(half.X, half.Y));
        var b = angle.RotateVec(new Vector2(half.X, -half.Y));
        return new Vector2(MathF.Max(MathF.Abs(a.X), MathF.Abs(b.X)), MathF.Max(MathF.Abs(a.Y), MathF.Abs(b.Y)));
    }

    private static float BoxGap(Box2 a, Box2 b)
    {
        var dx = MathF.Max(0f, MathF.Max(a.Left - b.Right, b.Left - a.Right));
        var dy = MathF.Max(0f, MathF.Max(a.Bottom - b.Top, b.Bottom - a.Top));
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    private void GridSpawns(EntityUid uid, GridSpawnComponent component)
    {
        if (!_cfg.GetCVar(CCVars.GridFill))
            return;

        var targetGrid = _station.GetLargestGrid(uid);

        if (targetGrid == null)
            return;

        // Spawn on a dummy map and try to FTL if possible, otherwise dump it.
        _mapSystem.CreateMap(out var mapId);

        var lowPop = EntityManager.System<LowPopSectorSystem>();
        foreach (var (key, group) in component.Groups)
        {
            if (!lowPop.IsGridSpawnGroupAllowed(key, out var countScale))
                continue;

            if (SpawnGroup(targetGrid.Value, uid, mapId, group, countScale) > 0)
                lowPop.NotifyGridSpawnGroupSpawned(uid, key);
        }

        _mapSystem.DeleteMap(mapId);
    }

    /// <summary>
    /// Spawns one named GridSpawn group around an already initialized station. Used when
    /// low-pop outposts unlock mid-round as online grows.
    /// </summary>
    public int SpawnNamedGridSpawnGroup(EntityUid stationUid, string groupKey)
    {
        if (!_cfg.GetCVar(CCVars.GridFill) ||
            !TryComp<GridSpawnComponent>(stationUid, out var component) ||
            !component.Groups.TryGetValue(groupKey, out var group))
            return 0;

        var targetGrid = _station.GetLargestGrid(stationUid);
        if (targetGrid == null)
            return 0;

        _mapSystem.CreateMap(out var mapId);
        var spawned = SpawnGroup(targetGrid.Value, stationUid, mapId, group, 1f);
        _mapSystem.DeleteMap(mapId);
        return spawned;
    }

    private int SpawnGroup(EntityUid targetGrid, EntityUid stationUid, MapId mapId, IGridSpawnGroup group, float countScale)
    {
        var spawnedCount = 0;
        var count = _random.Next(group.MinCount, group.MaxCount + 1);
        if (countScale < 1f)
            count = Math.Max(group.MinCount > 0 ? 1 : 0, (int)MathF.Round(count * countScale));

        for (var i = 0; i < count; i++)
        {
            EntityUid spawned;

            switch (group)
            {
                case DungeonSpawnGroup dungeon:
                    if (!TryDungeonSpawn(targetGrid, dungeon, out spawned))
                        continue;

                    break;
                case GridSpawnGroup grid:
                    if (!TryGridSpawn(targetGrid, stationUid, mapId, grid, out spawned))
                        continue;

                    break;
                default:
                    throw new NotImplementedException();
            }

            FinalizeGridSpawn(spawned, stationUid, group);
            spawnedCount++;
        }

        return spawnedCount;
    }

    private void FinalizeGridSpawn(EntityUid spawned, EntityUid? stationUid, IGridSpawnGroup group)
    {
        if (_protoManager.Resolve(group.NameDataset, out var dataset))
        {
            _metadata.SetEntityName(spawned, _salvage.GetFTLName(dataset, _random.Next()));
        }
        else if (!string.IsNullOrEmpty(group.NameLoc))
        {
            _metadata.SetEntityName(spawned, Loc.GetString(group.NameLoc));
        }

        if (group.Hide)
        {
            var iffComp = EnsureComp<IFFComponent>(spawned);
            iffComp.Flags |= IFFFlags.HideLabel;
            Dirty(spawned, iffComp);
        }

        if (group.StationGrid && stationUid is { } station)
            _station.AddGridToStation(station, spawned);

        EntityManager.AddComponents(spawned, group.AddComponents);
        // Visible GridSpawn stations and shuttles should always spawn with breathable air.
        if (!group.Hide)
            _atmosphere.EnsureBreathableAtmosphere(spawned);
    }

    private void OnGridFillMapInit(EntityUid uid, GridFillComponent component, MapInitEvent args)
    {
        if (!_cfg.GetCVar(CCVars.GridFill))
            return;

        if (TryFillDock(uid, component) == GridFillDockResult.Blocked)
            RetryGridFillDock(uid, 0);
    }

    private void RetryGridFillDock(EntityUid uid, int attempt)
    {
        if (attempt >= GridFillDockRetries)
        {
            if (TryComp<GridFillComponent>(uid, out var failed))
                Log.Warning($"Could not dock gridfill shuttle for {ToPrettyString(uid)} / {failed.Path}; the docking spot is occupied.");

            return;
        }

        Timer.Spawn(GridFillDockRetryDelay, () =>
        {
            if (TerminatingOrDeleted(uid) || !TryComp<GridFillComponent>(uid, out var component))
                return;

            if (TryFillDock(uid, component) == GridFillDockResult.Blocked)
                RetryGridFillDock(uid, attempt + 1);
        });
    }

    /// <summary>
    /// Loads the configured grid and docks it to the airlock if possible.
    /// </summary>
    private GridFillDockResult TryFillDock(EntityUid uid, GridFillComponent component)
    {
        if (!TryComp<DockingComponent>(uid, out var dock) ||
            !TryComp(uid, out TransformComponent? xform) ||
            xform.GridUid == null)
        {
            return GridFillDockResult.Failed;
        }

        // Spawn on a dummy map and try to dock if possible, otherwise dump it.
        _mapSystem.CreateMap(out var mapId);

        if (!_loader.TryLoadGrid(mapId, component.Path, out var grid))
        {
            Log.Error($"Error loading gridfill grid for {ToPrettyString(uid)} / {component.Path}");
            _mapSystem.DeleteMap(mapId);
            return GridFillDockResult.Failed;
        }

        var result = GridFillDockResult.Blocked;
        var escape = GetSingleDock(grid.Value);

        if (escape == null)
        {
            Log.Error($"Gridfill grid {component.Path} for {ToPrettyString(uid)} has no docking port.");
            result = GridFillDockResult.Failed;
        }
        else
        {
            var config = _dockSystem.GetDockingConfig(grid.Value, xform.GridUid.Value, escape.Value.Entity, escape.Value.Component, uid, dock);

            if (config != null)
            {
                var shuttleXform = Transform(grid.Value);
                FTLDock((grid.Value, shuttleXform), config);

                if (TryComp<StationMemberComponent>(xform.GridUid, out var stationMember))
                {
                    _station.AddGridToStation(stationMember.Station, grid.Value);
                }

                result = GridFillDockResult.Docked;
            }
        }

        if (result == GridFillDockResult.Docked)
        {
            foreach (var compReg in component.AddComponents.Values)
            {
                var compType = compReg.Component.GetType();

                if (HasComp(grid.Value, compType))
                    continue;

                var comp = Factory.GetComponent(compType);
                AddComp(grid.Value, comp, true);
            }
        }

        _mapSystem.DeleteMap(mapId);
        return result;
    }

    private enum GridFillDockResult : byte
    {
        Docked,
        /// <summary>
        /// The grid loaded but its docking spot is currently taken, so a later retry may succeed.
        /// </summary>
        Blocked,
        /// <summary>
        /// The grid or its docking port is missing, which retrying cannot fix.
        /// </summary>
        Failed,
    }

    private (EntityUid Entity, DockingComponent Component)? GetSingleDock(EntityUid uid)
    {
        var dockQuery = GetEntityQuery<DockingComponent>();
        var xformQuery = GetEntityQuery<TransformComponent>();
        var xform = xformQuery.GetComponent(uid);

        var rator = xform.ChildEnumerator;

        while (rator.MoveNext(out var child))
        {
            if (!dockQuery.TryGetComponent(child, out var dock))
                continue;

            return (child, dock);
        }

        return null;
    }
}
