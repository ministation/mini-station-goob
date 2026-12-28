// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Tiles;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Classifies a point or an entity into a sector zone. Purely geometric: callers decide
/// whether the zone is relevant for the current round. Pirate outposts only count for pirates
/// and trade centers are gray zones rather than green ones. Taipan and pirate outposts only
/// produce their special zone and have no gray ring around them.
/// </summary>
public sealed class SectorZoneSystem : EntitySystem
{
    /// <summary>Tiles outside a station shield that still count as green or special (gray for trade centers).</summary>
    public const float GreenBuffer = 200f;

    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SectorExpeditionSystem _sector = default!;

    /// <summary>
    /// Zone of an entity. Entities in containers or on grids resolve their grid through the
    /// parent chain, so protected grids stay green even away from any shield; trade center grids
    /// stay gray. Returns null when the map has no station or outpost shields.
    /// </summary>
    public SectorZoneKind? GetZone(EntityUid entity)
    {
        if (!Exists(entity))
            return null;

        var pirate = _sector.IsPirateObserver(entity);
        if (TryGetGrid(entity, out var grid) && HasComp<ProtectedGridComponent>(grid))
        {
            if (TryComp<SectorDeflectorComponent>(grid, out var gridShield) &&
                IsSpecialAnchor(grid, gridShield) && (!gridShield.Pirate || pirate))
            {
                return SectorZoneKind.Special;
            }

            // A pirate outpost protected grid is only special for pirates; for everyone else
            // the hidden outpost must not turn the surrounding space green or gray.
            if (!HasComp<PirateOutpostComponent>(grid))
                return IsTradeCenterAnchor(grid) ? SectorZoneKind.Gray : SectorZoneKind.Green;
        }

        if (!HasComp<TransformComponent>(entity))
            return null;

        var mapId = _transform.GetMapId(entity);
        if (mapId == MapId.Nullspace)
            return null;

        // A grid entity itself is classified by its AABB centre, not by its origin.
        var position = TryComp<MapGridComponent>(entity, out var entityGrid)
            ? _transform.GetWorldMatrix(entity).TransformBox(entityGrid.LocalAABB).Center
            : _transform.GetWorldPosition(entity);

        return GetZone(mapId, position, pirate);
    }

    /// <summary>
    /// Zone of a world position on the given map. Returns null when the map has no station
    /// or outpost shields; shuttle shields are ignored entirely. Trade center shields are gray
    /// inside their buffer, while green station shields take priority over them. Taipan and
    /// pirate anchors never contribute gray: outside their special buffer the zone is red or
    /// comes from a regular station or outpost anchor.
    /// </summary>
    public SectorZoneKind? GetZone(MapId mapId, Vector2 worldPosition, bool includePirate = true)
    {
        if (mapId == MapId.Nullspace)
            return null;

        var nearest = float.MaxValue;
        var hasAnchor = false;
        var tradeAnchor = false;

        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out var grid, out var shield, out var shieldXform))
        {
            // Station and outpost shields only; shuttle shields do not define zones.
            if (shield.ShuttleTier > 0 || shield.Radius <= 0f || shieldXform.MapID != mapId)
                continue;

            if (shield.Pirate && !includePirate)
                continue;

            hasAnchor = true;
            var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(shieldXform));
            var distance = Vector2.Distance(worldPosition, center);
            var anchorKind = GetAnchorZoneKind(grid, shield);
            if (distance <= shield.Radius + GreenBuffer)
            {
                if (anchorKind == SectorZoneKind.Gray)
                    tradeAnchor = true;
                else
                    return anchorKind;
            }

            // Taipan and the pirate outpost have no gray ring around their special zone.
            if (anchorKind != SectorZoneKind.Special && distance < nearest)
                nearest = distance;
        }

        if (!hasAnchor)
            return null;

        if (tradeAnchor)
            return SectorZoneKind.Gray;

        return nearest <= SectorStationSideComponent.ShuttleDetectionRange
            ? SectorZoneKind.Gray
            : SectorZoneKind.Red;
    }

    /// <summary>
    /// Dashed zone boundaries for the observer: one zone circle and one gray circle per visible
    /// station or outpost anchor. Trade centers use gray for the inner circle too, while special
    /// anchors repeat the inner radius so no gray circle is drawn around Taipan or the pirate outpost.
    /// Pirate outposts are included for pirates only.
    /// </summary>
    public List<SectorZoneCircle> GetZoneCircles(EntityUid observer, EntityUid? actor = null)
    {
        var result = new List<SectorZoneCircle>();
        if (!HasComp<TransformComponent>(observer))
            return result;

        var mapId = _transform.GetMapId(observer);
        if (mapId == MapId.Nullspace)
            return result;

        var pirate = _sector.IsPirateObserver(observer, actor);
        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out var grid, out var shield, out var shieldXform))
        {
            if (shield.ShuttleTier > 0 || shield.Radius <= 0f || shieldXform.MapID != mapId)
                continue;

            if (shield.Pirate && !pirate)
                continue;

            var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(shieldXform));
            var kind = GetAnchorZoneKind(grid, shield);
            var innerRadius = shield.Radius + GreenBuffer;
            var outerRadius = kind == SectorZoneKind.Special
                ? innerRadius
                : SectorStationSideComponent.ShuttleDetectionRange;
            result.Add(new SectorZoneCircle(
                mapId,
                center,
                innerRadius,
                outerRadius,
                kind));
        }

        return result;
    }

    /// <summary>
    /// Taipan and pirate outposts are special zones instead of green ones.
    /// </summary>
    public bool IsSpecialAnchor(EntityUid grid, SectorDeflectorComponent shield)
    {
        if (shield.Typan || shield.Pirate)
            return true;

        return TryComp<SectorStationSideComponent>(grid, out var side) &&
               side.Side == TypanWarSide.Typan &&
               side.HideOnRadar;
    }

    /// <summary>
    /// Trade centers, such as the trade mall and trade outposts, are gray zones instead of green
    /// ones. Taipan and pirate anchors stay special because IsSpecialAnchor is checked first.
    /// </summary>
    public bool IsTradeCenterAnchor(EntityUid grid)
    {
        return HasComp<AdventurerOutpostComponent>(grid) || HasComp<TradeStationComponent>(grid);
    }

    /// <summary>
    /// Zone a point gets inside this anchor's shield buffer: special for Taipan and pirate
    /// anchors, gray for trade centers and green for other stations and outposts.
    /// </summary>
    private SectorZoneKind GetAnchorZoneKind(EntityUid grid, SectorDeflectorComponent shield)
    {
        if (IsSpecialAnchor(grid, shield))
            return SectorZoneKind.Special;

        return IsTradeCenterAnchor(grid) ? SectorZoneKind.Gray : SectorZoneKind.Green;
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
