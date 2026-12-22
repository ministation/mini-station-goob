// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Spawn;

[TestFixture]
public sealed class AdventurerOutpostSpawnTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    [Test]
    public async Task PassengerSpawnsAtAdventurerOutpostOrCryo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpostGrid = default;
        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = -6; x <= 6; x++)
            {
                for (var y = -6; y <= 6; y++)
                    mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSys.AddGridToStation(station, grid.Owner);
            entMan.SpawnEntity("CryogenicSleepUnitSpawner", mapSys.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero));

            var outpost = mapSys.CreateGridEntity(map.MapId);
            outpostGrid = outpost.Owner;
            xformSys.SetWorldPosition(outpost.Owner, new Vector2(30f, 0f));
            mapSys.SetTile(outpost.Owner, outpost.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
            entMan.AddComponent<AdventurerOutpostComponent>(outpostGrid);
            stationSys.AddGridToStation(station, outpostGrid);
            entMan.SpawnEntity("SpawnPointPassenger", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, Vector2i.Zero));
        });

        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        const int spawnCount = 30;
        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < spawnCount; i++)
            {
                var result = spawning.SpawnPlayerCharacterOnStation(station, Passenger, profile);
                Assert.That(result, Is.Not.Null, "Passenger spawn returned no entity.");
                mobs.Add(result!.Value);
            }
        });

        await server.WaitAssertion(() =>
        {
            var atOutpost = 0;
            var inCryo = 0;
            foreach (var mob in mobs)
            {
                if (entMan.HasComponent<CryostorageContainedComponent>(mob))
                    inCryo++;
                else if (entMan.GetComponent<TransformComponent>(mob).GridUid == outpostGrid)
                    atOutpost++;
            }

            Assert.Multiple(() =>
            {
                Assert.That(atOutpost, Is.GreaterThan(0), "Some passengers must spawn at the adventurer outpost markers.");
                Assert.That(inCryo, Is.GreaterThan(0), "Some passengers must still spawn in cryo pods.");
                Assert.That(atOutpost + inCryo, Is.EqualTo(spawnCount), "Every passenger must spawn at the outpost or in cryo.");
            });
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
