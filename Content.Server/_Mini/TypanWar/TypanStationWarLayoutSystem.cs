// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using System.Numerics;
using Content.Server._TT.StationHandleJob;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Cargo.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Atmos;
using Content.Shared.Parallax;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Merges NT and Typan station grids onto one map with a fixed tile offset and repositions trade posts.
/// </summary>
public sealed class TypanStationWarLayoutSystem : EntitySystem
{
    private const float TradePostMinDistance = 90f;
    private const int TradePostPlacementAttempts = 48;

    /// <summary>Breathable surface mix matching MiniSilly / CorvaxPearl map atmosphere.</summary>
    private static readonly GasMixture SurfaceAtmosphereMixture = CreateSurfaceAtmosphere();

    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly DockingSystem _dock = default!;
    [Dependency] private readonly TTStationHandleJobSystem _stationHandleJobs = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TypanWarStartedEvent>(OnWarStarted);
    }

    private void OnWarStarted(TypanWarStartedEvent ev)
    {
        if (!TryComp<TypanStationWarRuleComponent>(ev.Rule, out var rule) || rule.LayoutApplied)
            return;

        if (!_stationHandleJobs.IsWarNanotrasenStation(ev.NtStation) ||
            !_stationHandleJobs.IsTypanFactionStation(ev.TypanStation))
        {
            Log.Error(
                $"Typan station war layout: invalid station pairing NT={ToPrettyString(ev.NtStation)} Typan={ToPrettyString(ev.TypanStation)}.");
            RaiseLocalEvent(new TypanWarLayoutFailedEvent(ev.Rule));
            return;
        }

        if (!TryComp<StationDataComponent>(ev.NtStation, out var ntData) ||
            !TryComp<StationDataComponent>(ev.TypanStation, out var typanData))
        {
            Log.Error("Typan station war layout: missing station data.");
            RaiseLocalEvent(new TypanWarLayoutFailedEvent(ev.Rule));
            return;
        }

        var ntGrid = _station.GetLargestGrid((ev.NtStation, ntData));
        var typanGrid = _station.GetLargestGrid((ev.TypanStation, typanData));

        if (ntGrid == null || typanGrid == null)
        {
            Log.Error("Typan station war layout: could not resolve largest station grids.");
            RaiseLocalEvent(new TypanWarLayoutFailedEvent(ev.Rule));
            return;
        }

        if (!TryComp<TransformComponent>(ntGrid, out var ntXform) || ntXform.MapID == MapId.Nullspace)
        {
            Log.Error("Typan station war layout: NT grid has no map.");
            RaiseLocalEvent(new TypanWarLayoutFailedEvent(ev.Rule));
            return;
        }

        // SetMapCoordinates clears physics joints but leaves DockingComponent.DockedWith set.
        // Undock first so posts / guest shuttles are not left half-docked across maps.
        UndockStationGrids(ntData);
        UndockStationGrids(typanData);

        var ntMap = ntXform.MapID;
        var ntCenter = GetGridCenter(ntGrid.Value);
        if (ntCenter.LengthSquared() > 0.001f)
        {
            foreach (var grid in _map.GetAllGrids(ntMap))
                _transform.SetWorldPosition(grid.Owner, _transform.GetWorldPosition(grid.Owner) - ntCenter);
            ntCenter = GetGridCenter(ntGrid.Value);
        }

        var separation = new Vector2(rule.StationSeparationTiles, 0f);
        var typanCenter = GetGridCenter(typanGrid.Value);
        var offset = ntCenter + separation - typanCenter;

        // Move every grid of the Typan map so pre-placed shuttles survive the merge.
        IEnumerable<EntityUid> typanGrids = Transform(typanGrid.Value).MapID == ntMap
            ? typanData.Grids
            : _map.GetAllGrids(Transform(typanGrid.Value).MapID).Select(grid => grid.Owner).ToList();

        foreach (var grid in typanGrids)
        {
            if (!TryComp(grid, out TransformComponent? gridXform))
                continue;

            var worldPos = _transform.GetWorldPosition(gridXform);
            _transform.SetMapCoordinates(grid, new MapCoordinates(worldPos + offset, ntMap));
        }

        RepositionTradeGrids(ev.NtStation, ntData, ntGrid.Value, rule.TradePostMaxDistanceTiles);
        RepositionTradeGrids(ev.TypanStation, typanData, typanGrid.Value, rule.TradePostMaxDistanceTiles);
        RepositionPirateOutpost(ev.NtStation, ntGrid.Value, MathF.Max(rule.StationSeparationTiles, 1200f));

        ApplyWarMapEnvironment(ntMap, rule);

        rule.LayoutApplied = true;
        Log.Info($"Typan station war layout: merged Typan grids onto map {ntMap} with {rule.StationSeparationTiles} tile offset.");

        RaiseLocalEvent(new TypanWarLayoutReadyEvent(ev.Rule, ev.NtStation, ev.TypanStation));
    }

    private void UndockStationGrids(StationDataComponent stationData)
    {
        foreach (var grid in stationData.Grids.ToList())
            _dock.UndockDocks(grid);
    }

    private Vector2 GetGridCenter(EntityUid grid)
    {
        if (TryComp<MapGridComponent>(grid, out var mapGrid))
            return _transform.GetWorldMatrix(grid).TransformBox(mapGrid.LocalAABB).Center;

        return _transform.GetWorldPosition(grid);
    }

    /// <summary>
    /// Keeps the pirate outpost away from the station and the sector centre, opposite Taipan.
    /// </summary>
    private void RepositionPirateOutpost(EntityUid ntStation, EntityUid ntGrid, float separation)
    {
        if (!TryComp<MapGridComponent>(ntGrid, out var ntMapGrid) || !TryComp<TransformComponent>(ntGrid, out var ntXform))
            return;

        var ntCenter = _transform.GetWorldMatrix(ntXform).TransformBox(ntMapGrid.LocalAABB).Center;
        var mapId = ntXform.MapID;
        var grids = new List<Entity<MapGridComponent>>();

        var pirates = EntityQueryEnumerator<PirateOutpostComponent, MapGridComponent, TransformComponent>();
        while (pirates.MoveNext(out var grid, out _, out var gridComp, out var gridXform))
        {
            if (gridXform.MapID != mapId)
                continue;

            if (TryComp<StationMemberComponent>(grid, out var member) && member.Station != ntStation)
                continue;

            var origin = _transform.GetWorldPosition(gridXform);
            var center = _transform.GetWorldMatrix(gridXform).TransformBox(gridComp.LocalAABB).Center;
            var placed = false;
            // Prefer the side opposite Taipan, then nearby spots, so the hidden cove never lands inside another grid.
            for (var ring = 0; ring < 4 && !placed; ring++)
            {
                var distance = separation + ring * 100f;
                foreach (var bearing in new[] { 180f, 150f, 210f, 120f, 240f, 90f, 270f })
                {
                    var target = ntCenter + Angle.FromDegrees(bearing).RotateVec(new Vector2(distance, 0f));
                    _transform.SetWorldPosition(grid, origin + target - center);
                    if (HasBlockingOverlap(grid, gridComp, mapId, grids))
                        continue;

                    placed = true;
                    break;
                }
            }

            if (!placed)
            {
                _transform.SetWorldPosition(grid, origin + ntCenter - new Vector2(separation, 0f) - center);
                Log.Warning($"Typan station war layout: failed to find a free spot for pirate outpost {grid} near {separation}m.");
            }
        }
    }

    private void ApplyWarMapEnvironment(MapId mapId, TypanStationWarRuleComponent rule)
    {
        var mapUid = _map.GetMap(mapId);
        var isSurface = IsSurfaceMap(mapUid, rule.SurfaceParallax);

        if (isSurface)
        {
            EnsureComp<ParallaxComponent>(mapUid, out var parallax);
            parallax.Parallax = rule.SurfaceParallax;
            Dirty(mapUid, parallax);

            // Keep / restore breathable planet atmosphere so Typan space tiles aren't vacuum.
            _atmos.SetMapAtmosphere(mapUid, space: false, SurfaceAtmosphereMixture);
            Log.Info($"Typan station war layout: kept surface parallax '{rule.SurfaceParallax}' with map atmosphere on map {mapId}.");
            return;
        }

        if (string.IsNullOrWhiteSpace(rule.WarParallax))
            return;

        EnsureComp<ParallaxComponent>(mapUid, out var warParallax);
        warParallax.Parallax = rule.WarParallax;
        Dirty(mapUid, warParallax);
    }

    private bool IsSurfaceMap(EntityUid mapUid, string surfaceParallax)
    {
        if (string.IsNullOrWhiteSpace(surfaceParallax))
            return false;

        return TryComp<ParallaxComponent>(mapUid, out var parallax)
               && string.Equals(parallax.Parallax, surfaceParallax, StringComparison.OrdinalIgnoreCase);
    }

    private static GasMixture CreateSurfaceAtmosphere()
    {
        var moles = new float[Atmospherics.AdjustedNumberOfGases];
        moles[(int) Gas.Oxygen] = 21.824879f;
        moles[(int) Gas.Nitrogen] = 82.10312f;
        var mixture = new GasMixture(moles, 288.15f, 2500f);
        mixture.MarkImmutable();
        return mixture;
    }

    private void RepositionTradeGrids(EntityUid station, StationDataComponent stationData, EntityUid anchorGrid, float maxDistance)
    {
        foreach (var grid in stationData.Grids)
        {
            if (grid == anchorGrid || !HasComp<TradeStationComponent>(grid))
                continue;

            // Trade posts may still be docked to shuttles after the map merge.
            _dock.UndockDocks(grid);

            if (!TryPlaceTradeGridNearStation(grid, anchorGrid, maxDistance))
                Log.Warning($"Typan station war layout: failed to reposition trade grid {grid} within {maxDistance}m of station {station}.");
        }
    }

    private bool TryPlaceTradeGridNearStation(EntityUid tradeGrid, EntityUid anchorGrid, float maxDistance)
    {
        if (!TryComp(tradeGrid, out MapGridComponent? tradeMapGrid) ||
            !TryComp(anchorGrid, out TransformComponent? anchorXform))
        {
            return false;
        }

        var anchorCenter = GetGridCenter(anchorGrid);
        var tradeExtent = MathF.Max(tradeMapGrid.LocalAABB.Width, tradeMapGrid.LocalAABB.Height) * 0.5f;
        var minDistance = TradePostMinDistance + tradeExtent;
        var maxDist = maxDistance - tradeExtent;

        if (maxDist <= minDistance)
            maxDist = minDistance + 20f;

        var mapId = anchorXform.MapID;
        var localCenter = tradeMapGrid.LocalAABB.Center;
        var grids = new List<Entity<MapGridComponent>>();

        for (var attempt = 0; attempt < TradePostPlacementAttempts; attempt++)
        {
            var angle = _random.NextAngle();
            var distance = _random.NextFloat(minDistance, maxDist);
            var targetCenter = anchorCenter + angle.RotateVec(new Vector2(distance, 0f));
            var worldOrigin = targetCenter - localCenter;

            _transform.SetWorldPositionRotation(tradeGrid, worldOrigin, Angle.Zero);

            if (!IsWithinDistance(tradeGrid, tradeMapGrid, anchorCenter, maxDistance))
                continue;

            if (HasBlockingOverlap(tradeGrid, tradeMapGrid, mapId, grids))
                continue;

            return true;
        }

        foreach (var bearing in new[] { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f })
        {
            for (var distance = minDistance; distance <= maxDist; distance += 35f)
            {
                var targetCenter = anchorCenter + Angle.FromDegrees(bearing).RotateVec(new Vector2(distance, 0f));
                var worldOrigin = targetCenter - localCenter;

                _transform.SetWorldPositionRotation(tradeGrid, worldOrigin, Angle.Zero);

                if (!IsWithinDistance(tradeGrid, tradeMapGrid, anchorCenter, maxDistance))
                    continue;

                if (HasBlockingOverlap(tradeGrid, tradeMapGrid, mapId, grids))
                    continue;

                return true;
            }
        }

        return false;
    }

    private bool IsWithinDistance(EntityUid tradeGrid, MapGridComponent tradeMapGrid, Vector2 anchorCenter, float maxDistance)
    {
        var tradeAabb = _transform.GetWorldMatrix(tradeGrid).TransformBox(tradeMapGrid.LocalAABB);
        return Vector2.Distance(tradeAabb.Center, anchorCenter) <= maxDistance;
    }

    private bool HasBlockingOverlap(
        EntityUid tradeGrid,
        MapGridComponent tradeMapGrid,
        MapId mapId,
        List<Entity<MapGridComponent>> grids)
    {
        var tradeAabb = _transform.GetWorldMatrix(tradeGrid).TransformBox(tradeMapGrid.LocalAABB);

        grids.Clear();
        _map.FindGridsIntersecting(mapId, tradeAabb, ref grids);

        foreach (var (uid, gridComp) in grids)
        {
            if (uid == tradeGrid)
                continue;

            var otherAabb = _transform.GetWorldMatrix(uid).TransformBox(gridComp.LocalAABB);
            var intersection = tradeAabb.Intersect(otherAabb);

            if (intersection.IsEmpty())
                continue;

            if (intersection.Width * intersection.Height > 4f)
                return true;
        }

        return false;
    }
}
