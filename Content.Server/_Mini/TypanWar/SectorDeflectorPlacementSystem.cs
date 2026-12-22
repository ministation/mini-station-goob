// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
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

            if (protoId == ConsoleProto)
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

        for (var radius = 1; radius <= 8; radius++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius)
                        continue;

                    var tile = anchorTile + new Vector2i(dx, dy);
                    if (!_map.TryGetTileRef(grid, mapGrid, tile, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                        continue;

                    if (_turf.IsTileBlocked(tileRef, CollisionGroup.MobMask))
                        continue;

                    var spawnCoords = new EntityCoordinates(grid, tile.X + 0.5f, tile.Y + 0.5f);
                    var console = Spawn(ConsoleProto, spawnCoords);
                    _transform.SetLocalRotation(console, 0f);
                    return;
                }
            }
        }

        Log.Warning($"Sector deflector: no free tile near bridge console on grid {ToPrettyString(grid)}.");
    }
}
