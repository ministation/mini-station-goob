// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Lavaland.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Lavaland.Procedural.Components;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared.Station.Components;
using NUnit.Framework;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Lavaland.Shuttles;

/// <summary>
/// The Lavaland mining shuttle must only target its owning station and the Lavaland outpost.
/// A merged sector map (where Typan shares a map id with the main station) used to make the
/// console resolve the wrong station, allowing the shuttle to dock at Typan or other outposts.
/// </summary>
[TestFixture]
[TestOf(typeof(DockingConsoleSystem))]
public sealed class MiningShuttleDockingTest
{
    [Test]
    public async Task MiningShuttleResolvesOnlyOwnStationAndLavalandOutpost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var consoleSystem = server.System<DockingConsoleSystem>();
        var loader = server.System<MapLoaderSystem>();

        var ntMain = map.Grid.Owner;
        EntityUid ntStation = default;
        EntityUid typanMain = default;
        EntityUid typanStation = default;
        EntityUid lavalandOutpost = default;
        EntityUid foreignOutpost = default;
        EntityUid shuttle = default;
        MapId shuttleMapId = default;
        MapId lavalandMapId = default;
        MapId foreignMapId = default;

        await server.WaitAssertion(() =>
        {
            // Main station grid with the only dock belonging to the owned station.
            SpawnMiningDock(entMan, ntMain, map.Tile.Tile, maps, new Vector2(1f, 0f));
            ntStation = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(ntStation);
            stationSystem.AddGridToStation(ntStation, ntMain);

            // Typan station shares the same map id (one-sector layout) and also has a mining tag dock.
            var typanGrid = maps.CreateGridEntity(map.MapId);
            typanMain = typanGrid.Owner;
            maps.SetTile(typanGrid, Vector2i.Zero, map.Tile.Tile);
            SpawnMiningDock(entMan, typanMain, map.Tile.Tile, maps, new Vector2(1f, 0f));
            typanStation = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(typanStation);
            stationSystem.AddGridToStation(typanStation, typanMain);

            // A separate outpost map that is not Lavaland must not be a valid destination.
            maps.CreateMap(out foreignMapId);
            var foreignGrid = maps.CreateGridEntity(foreignMapId);
            foreignOutpost = foreignGrid.Owner;
            maps.SetTile(foreignGrid, Vector2i.Zero, map.Tile.Tile);
            SpawnMiningDock(entMan, foreignOutpost, map.Tile.Tile, maps, new Vector2(1f, 0f));
            var foreignStation = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, foreignMapId));
            entMan.EnsureComponent<StationDataComponent>(foreignStation);
            stationSystem.AddGridToStation(foreignStation, foreignOutpost);

            // Lavaland map with a large planet grid and a smaller outpost grid.
            maps.CreateMap(out lavalandMapId);
            var planetGrid = maps.CreateGridEntity(lavalandMapId);
            maps.SetTile(planetGrid, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(planetGrid, new Vector2i(1, 0), map.Tile.Tile);
            maps.SetTile(planetGrid, new Vector2i(2, 0), map.Tile.Tile);

            var outpostGrid = maps.CreateGridEntity(lavalandMapId);
            lavalandOutpost = outpostGrid.Owner;
            maps.SetTile(outpostGrid, Vector2i.Zero, map.Tile.Tile);
            entMan.EnsureComponent<LavalandStationComponent>(lavalandOutpost);
            SpawnMiningDock(entMan, lavalandOutpost, map.Tile.Tile, maps, new Vector2(1f, 0f));

            // Load the real mining shuttle on a temporary map and attach it to the main station.
            maps.CreateMap(out shuttleMapId);
            Assert.That(
                loader.TryLoadGrid(shuttleMapId, new ResPath("/Maps/_CorvaxGoob/Lavaland/mining.yml"), out var loaded),
                Is.True, "failed to load the mining shuttle");
            shuttle = loaded!.Value.Owner;
            entMan.EventBus.RaiseLocalEvent(shuttle, new ShuttleAddStationEvent(ntStation), false);

            var docking = entMan.GetComponent<DockingShuttleComponent>(shuttle);
            Assert.That(docking.Station, Is.EqualTo(ntStation),
                "the mining shuttle must remember its owning station entity");
            var destinations = docking.Destinations;
            var hasStationDestination = false;
            foreach (var dest in destinations)
            {
                if (dest.Map == map.MapId)
                {
                    hasStationDestination = true;
                    break;
                }
            }
            Assert.That(hasStationDestination, Is.True,
                "the owning station map must be added as a destination");
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            var docking = entMan.GetComponent<DockingShuttleComponent>(shuttle);

            var stationDestination = new DockingDestination { Name = "Station", Map = map.MapId };
            Assert.That(consoleSystem.TryResolveDestination((shuttle, docking), stationDestination, out var stationTarget),
                Is.True, "the owned station destination must resolve");
            Assert.That(stationTarget, Is.EqualTo(ntMain),
                "the shared map must resolve to the owned station, not Typan");

            var foreignDestination = new DockingDestination { Name = "Foreign", Map = foreignMapId };
            Assert.That(consoleSystem.TryResolveDestination((shuttle, docking), foreignDestination, out _),
                Is.False, "another station/outpost on a different map must not be a valid destination");

            var lavalandDestination = new DockingDestination { Name = "Lavaland", Map = lavalandMapId };
            Assert.That(consoleSystem.TryResolveDestination((shuttle, docking), lavalandDestination, out var lavalandTarget),
                Is.True, "the Lavaland outpost destination must resolve");
            Assert.That(lavalandTarget, Is.EqualTo(lavalandOutpost),
                "the Lavaland destination must resolve to the outpost grid, not the planet grid");
            Assert.That(consoleSystem.FindLargestGrid(lavalandMapId), Is.EqualTo(lavalandOutpost),
                "the Lavaland outpost must win over the planet grid");
        });

        await server.WaitAssertion(() =>
        {
            if (maps.MapExists(foreignMapId))
                maps.DeleteMap(foreignMapId);
            if (maps.MapExists(lavalandMapId))
                maps.DeleteMap(lavalandMapId);
            if (maps.MapExists(shuttleMapId))
                maps.DeleteMap(shuttleMapId);
        });

        await pair.CleanReturnAsync();
    }

    private static void SpawnMiningDock(
        IEntityManager entMan,
        EntityUid grid,
        Tile tile,
        SharedMapSystem maps,
        Vector2 localPosition)
    {
        var cell = new Vector2i((int) localPosition.X, (int) localPosition.Y);
        var gridComp = entMan.GetComponent<MapGridComponent>(grid);
        maps.SetTile(grid, gridComp, cell, tile);
        entMan.SpawnEntity("AirlockExternalGlassShuttleMining",
            new EntityCoordinates(grid, localPosition));
    }
}
