// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Tiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Classifies a point or an entity into a sector zone. Purely geometric: callers decide
/// whether the zone is relevant for the current round.
/// </summary>
public sealed class SectorZoneSystem : EntitySystem
{
    /// <summary>Tiles outside a station shield that still count as green.</summary>
    public const float GreenBuffer = 300f;

    [Dependency] private readonly SharedTransformSystem _transform = default!;

    /// <summary>
    /// Zone of an entity. Entities in containers or on grids resolve their grid through the
    /// parent chain, so protected grids stay green even away from any shield.
    /// Returns null when the map has no station or outpost shields.
    /// </summary>
    public SectorZoneKind? GetZone(EntityUid entity)
    {
        if (!Exists(entity))
            return null;

        if (TryGetGrid(entity, out var grid) && HasComp<ProtectedGridComponent>(grid))
            return SectorZoneKind.Green;

        if (!HasComp<TransformComponent>(entity))
            return null;

        var mapId = _transform.GetMapId(entity);
        if (mapId == MapId.Nullspace)
            return null;

        // A grid entity itself is classified by its AABB centre, not by its origin.
        var position = TryComp<MapGridComponent>(entity, out var entityGrid)
            ? _transform.GetWorldMatrix(entity).TransformBox(entityGrid.LocalAABB).Center
            : _transform.GetWorldPosition(entity);

        return GetZone(mapId, position);
    }

    /// <summary>
    /// Zone of a world position on the given map. Returns null when the map has no station
    /// or outpost shields; shuttle shields are ignored entirely.
    /// </summary>
    public SectorZoneKind? GetZone(MapId mapId, Vector2 worldPosition)
    {
        if (mapId == MapId.Nullspace)
            return null;

        var nearest = float.MaxValue;
        var hasAnchor = false;

        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out _, out var shield, out var shieldXform))
        {
            // Station and outpost shields only; shuttle shields do not define zones.
            if (shield.ShuttleTier > 0 || shield.Radius <= 0f || shieldXform.MapID != mapId)
                continue;

            hasAnchor = true;
            var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(shieldXform));
            var distance = Vector2.Distance(worldPosition, center);
            if (distance <= shield.Radius + GreenBuffer)
                return SectorZoneKind.Green;

            if (distance < nearest)
                nearest = distance;
        }

        if (!hasAnchor)
            return null;

        return nearest <= SectorStationSideComponent.ShuttleDetectionRange
            ? SectorZoneKind.Gray
            : SectorZoneKind.Red;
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

            if (!TryComp<TransformComponent>(current, out var xform))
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
}
