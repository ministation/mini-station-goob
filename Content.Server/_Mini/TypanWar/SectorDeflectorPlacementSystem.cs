// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Server.Power.SMES;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.TypanWar;

/// <summary>Adds the deflector console next to the bridge communications console of a station grid.</summary>
public sealed class SectorDeflectorPlacementSystem : EntitySystem
{
    private const string ConsoleProto = "ComputerSectorDeflector";
    private static readonly HashSet<string> BridgeAnchors = new() { "ComputerComms", "ComputerTypanComms" };

    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    public void Place(EntityUid grid)
    {
        if (!TryComp<MapGridComponent>(grid, out var mapGrid) || !TryComp<TransformComponent>(grid, out var gridXform) ||
            gridXform.MapID == MapId.Nullspace)
            return;

        var hasConsole = false;
        const int target = 3;
        var generatorProto = TryComp<SectorDeflectorComponent>(grid, out var shield) && shield.Typan
            ? "SectorDeflectorGeneratorTypan"
            : "SectorDeflectorGenerator";
        var generators = 0;
        var powerTiles = new List<Vector2i>();
        EntityUid? anchor = null;
        var bestDistance = float.MaxValue;
        var mapId = gridXform.MapID;
        var gridMatrix = _transform.GetInvWorldMatrix(gridXform);
        var center = mapGrid.LocalAABB.Center;

        var entities = EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (entities.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.GridUid != grid || meta.EntityPrototype?.ID is not { } protoId)
                continue;

            hasConsole |= protoId == ConsoleProto;
            if (xform.Anchored && HasComp<DeflectorGeneratorComponent>(uid))
                generators++;
            if (xform.Anchored && HasComp<SmesComponent>(uid))
                powerTiles.Add(_map.TileIndicesFor(grid, mapGrid, new MapCoordinates(_transform.GetWorldPosition(xform), mapId)));

            if (hasConsole && generators >= target)
                return;

            if (!BridgeAnchors.Contains(protoId))
                continue;

            var local = Vector2.Transform(_transform.GetWorldPosition(xform), gridMatrix);
            var distance = Vector2.DistanceSquared(local, center);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                anchor = uid;
            }
        }

        Vector2i anchorTile;
        if (anchor is { } anchorUid && TryComp<TransformComponent>(anchorUid, out var anchorXform))
        {
            anchorTile = _map.TileIndicesFor(grid, mapGrid, new MapCoordinates(_transform.GetWorldPosition(anchorXform), mapId));
        }
        else
        {
            anchorTile = _map.TileIndicesFor(grid, mapGrid, new MapCoordinates(Vector2.Transform(center, _transform.GetWorldMatrix(gridXform)), mapId));
        }

        if (!hasConsole && !TryPlace(anchorTile, ConsoleProto))
            Log.Warning($"No space for deflector console on {ToPrettyString(grid)}.");

        // Prefer separate SMES locations, with the bridge as a fallback for small grids.
        foreach (var tile in powerTiles)
        {
            if (generators >= target)
                return;
            if (TryPlace(tile, generatorProto))
                generators++;
        }

        while (generators < target && TryPlace(anchorTile, generatorProto))
            generators++;

        if (generators < target)
            Log.Warning($"Only {generators} deflector generators fit on {ToPrettyString(grid)}.");

        bool TryPlace(Vector2i origin, string prototype)
        {
            for (var radius = 1; radius <= 8; radius++)
            {
                for (var dx = -radius; dx <= radius; dx++)
                {
                    for (var dy = -radius; dy <= radius; dy++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                            continue;

                        var tile = origin + new Vector2i(dx, dy);
                        if (!_map.TryGetTileRef(grid, mapGrid, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                            continue;

                        if (_turf.IsTileBlocked(tileRef, CollisionGroup.MobMask))
                            continue;

                        var coords = new EntityCoordinates(grid, tile.X + 0.5f, tile.Y + 0.5f);
                        var machine = Spawn(prototype, coords);
                        _transform.SetLocalRotation(machine, 0f);
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
