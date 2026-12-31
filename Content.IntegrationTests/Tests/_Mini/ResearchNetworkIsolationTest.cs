// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Research.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Research.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class ResearchNetworkIsolationTest
{
    [Test]
    public async Task SeparateGridsKeepIndependentResearchNetworks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var research = server.System<ResearchSystem>();

        var testMap = await pair.CreateTestMap();

        EntityUid stationServer = default;
        EntityUid stationConsole = default;
        EntityUid shuttleServer = default;
        EntityUid shuttleConsole = default;

        await server.WaitPost(() =>
        {
            var stationGrid = testMap.Grid.Owner;
            var shuttleGrid = mapSys.CreateGridEntity(testMap.MapId);
            mapSys.SetTile(shuttleGrid, Vector2i.Zero, testMap.Tile.Tile);

            // The consoles spawn on a second tile, so make sure both grids have it.
            mapSys.SetTile(new Entity<MapGridComponent>(stationGrid, testMap.Grid.Comp), new Vector2i(1, 0), testMap.Tile.Tile);
            mapSys.SetTile(shuttleGrid, new Vector2i(1, 0), testMap.Tile.Tile);

            stationServer = entMan.SpawnEntity("ResearchAndDevelopmentServer",
                new EntityCoordinates(stationGrid, 0.5f, 0.5f));
            stationConsole = entMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(stationGrid, 1.5f, 0.5f));
            shuttleServer = entMan.SpawnEntity("ResearchAndDevelopmentServer",
                new EntityCoordinates(shuttleGrid, 0.5f, 0.5f));
            shuttleConsole = entMan.SpawnEntity("ComputerResearchAndDevelopment",
                new EntityCoordinates(shuttleGrid, 1.5f, 0.5f));
        });

        await server.WaitRunTicks(5);
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var stationClient = entMan.GetComponent<ResearchClientComponent>(stationConsole);
            var shuttleClient = entMan.GetComponent<ResearchClientComponent>(shuttleConsole);
            var stationServerComp = entMan.GetComponent<ResearchServerComponent>(stationServer);
            var shuttleServerComp = entMan.GetComponent<ResearchServerComponent>(shuttleServer);

            Assert.Multiple(() =>
            {
                Assert.That(stationClient.Server, Is.EqualTo(stationServer));
                Assert.That(shuttleClient.Server, Is.EqualTo(shuttleServer));
                Assert.That(stationServerComp.Clients, Does.Contain(stationConsole));
                Assert.That(shuttleServerComp.Clients, Does.Contain(shuttleConsole));
                Assert.That(stationServerComp.Clients, Does.Not.Contain(shuttleConsole));
                Assert.That(shuttleServerComp.Clients, Does.Not.Contain(stationConsole));
            });

            var stationPointsBefore = stationServerComp.Points;
            var shuttlePointsBefore = shuttleServerComp.Points;
            research.ModifyServerPoints(shuttleServer, "General", 50);

            Assert.Multiple(() =>
            {
                Assert.That(shuttleServerComp.Points, Is.EqualTo(shuttlePointsBefore + 50));
                Assert.That(stationServerComp.Points, Is.EqualTo(stationPointsBefore));
            });

            // Research consoles must not require an access card to unlock technologies.
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<AccessReaderComponent>(stationConsole), Is.False);
                Assert.That(entMan.HasComponent<AccessReaderComponent>(shuttleConsole), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }
}
