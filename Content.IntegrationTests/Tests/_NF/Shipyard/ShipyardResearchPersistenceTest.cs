// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using System.Numerics;
using Content.Server._Mini.Research.Systems;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.Research.Components;
using Content.Shared.Station.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class ShipyardResearchPersistenceTest
{
    [Test]
    public async Task StationAndTypanResearchPersistWhenShuttleSavedToHangar()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var resources = server.ResolveDependency<IResourceManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var researchFile = new ResPath("/research_servers.json");
            var buyer = Guid.NewGuid();
            var directory = new ResPath($"/Shipyard/{buyer:N}");

            try
            {
                if (resources.UserData.Exists(researchFile))
                    resources.UserData.Delete(researchFile);

                const string vessel = "Garden";
                var yard = server.System<ShipyardSystem>();
                var persistence = server.System<ResearchServerPersistenceSystem>();
                var research = server.System<ResearchSystem>();
                var credits = 100_000;

                void Pay(int cost, Func<bool> deliver)
                {
                    if (credits < cost)
                        return;
                    credits -= cost;
                    if (!deliver())
                        credits += cost;
                }

                var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                void Order(string id, bool recall = false)
                {
                    consoleComp.NextPurchaseTime = TimeSpan.Zero;
                    yard.Order((console, consoleComp), actor, buyer,
                        new ShipyardConsolePurchaseMessage(id, recall) { Actor = actor }, () => true, Pay);
                }

                var home = map.Grid.Owner;
                var homeTile = new EntityCoordinates(home, 0.5f, 0.5f);
                var oldStationServer = entMan.SpawnEntity("ResearchAndDevelopmentServer", homeTile);
                var oldTypanServer = entMan.SpawnEntity("ResearchAndDevelopmentServerTypan", homeTile);

                research.AddTechnology(oldStationServer, "UpgradedParts");
                research.AddTechnology(oldTypanServer, "TypanHydroponics");
                research.ModifyServerPoints(oldStationServer, "General", 777);
                research.ModifyServerPoints(oldTypanServer, "General", 888);

                Order(vessel);
                Assert.That(mapSystem.GetAllGrids(map.MapId).Any(g => g.Owner != home), Is.True,
                    "test shuttle must be deployed");

                // Manual return to hangar saves the shuttle and must save station/Typan research too.
                Order(vessel, recall: true);

                var shipPath = new ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
                Assert.That(resources.UserData.Exists(shipPath), Is.True, "shuttle must be stored in hangar");
                Assert.That(resources.UserData.Exists(researchFile), Is.True,
                    "storing a shuttle must persist station/Typan R&D research");
                Assert.That(resources.UserData.TryReadAllText(researchFile, out var saved), Is.True);
                Assert.That(saved, Does.Contain("UpgradedParts"));
                Assert.That(saved, Does.Contain("TypanHydroponics"));
                Assert.That(saved, Does.Contain("777"));
                Assert.That(saved, Does.Contain("888"));

                // Round-end SaveShips also updates persisted research even when more research was done.
                research.AddTechnology(oldStationServer, "PartsBluespace");
                research.AddTechnology(oldTypanServer, "TypanAdvancedEntertainment");
                research.ModifyServerPoints(oldStationServer, "General", 123);
                research.ModifyServerPoints(oldTypanServer, "General", 112);

                Order(vessel, recall: true);
                Assert.That(mapSystem.GetAllGrids(map.MapId).Any(g => g.Owner != home), Is.True,
                    "stored shuttle must be recalled for round-end test");
                yard.SaveShips();

                Assert.That(resources.UserData.TryReadAllText(researchFile, out var savedAtRoundEnd), Is.True);
                Assert.That(savedAtRoundEnd, Does.Contain("PartsBluespace"));
                Assert.That(savedAtRoundEnd, Does.Contain("TypanAdvancedEntertainment"));
                Assert.That(savedAtRoundEnd, Does.Contain("900"));
                Assert.That(savedAtRoundEnd, Does.Contain("1000"));

                // Simulate next round: old station/Typan servers are gone; fresh map servers spawn.
                foreach (var grid in mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => g != home).ToList())
                    entMan.DeleteEntity(grid);
                entMan.DeleteEntity(oldStationServer);
                entMan.DeleteEntity(oldTypanServer);

                yard.OnRoundRestart(new RoundRestartCleanupEvent());
                persistence.OnRoundRestart(new RoundRestartCleanupEvent());

                var restoredStationServer = entMan.SpawnEntity("ResearchAndDevelopmentServer", homeTile);
                var restoredTypanServer = entMan.SpawnEntity("ResearchAndDevelopmentServerTypan", homeTile);

                var stationTech = entMan.GetComponent<TechnologyDatabaseComponent>(restoredStationServer).ResearchedTechnologies;
                var typanTech = entMan.GetComponent<TechnologyDatabaseComponent>(restoredTypanServer).ResearchedTechnologies;

                Assert.That(stationTech, Does.Contain("UpgradedParts"));
                Assert.That(stationTech, Does.Contain("PartsBluespace"));
                Assert.That(typanTech, Does.Contain("TypanHydroponics"));
                Assert.That(typanTech, Does.Contain("TypanAdvancedEntertainment"));

                Assert.That(entMan.GetComponent<ResearchServerComponent>(restoredStationServer).Points, Is.EqualTo(900));
                Assert.That(entMan.GetComponent<ResearchServerComponent>(restoredTypanServer).Points, Is.EqualTo(1000));
            }
            finally
            {
                if (resources.UserData.Exists(directory))
                    resources.UserData.Delete(directory);
                if (resources.UserData.Exists(researchFile))
                    resources.UserData.Delete(researchFile);
            }
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
