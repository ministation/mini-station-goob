// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.GameTicking;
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
public sealed class NfsdOutpostSpawnTest
{
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";
    private static readonly ProtoId<JobPrototype> WardenHelper = "WardenHelper";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> SecurityOfficer = "SecurityOfficer";

    [Test]
    public async Task PilotsAndWardenHelperSpawnAtSecurityOutpost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var spawning = server.System<StationSpawningSystem>();

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: true);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile);
                Assert.That(result, Is.Not.Null, "Pilot spawn returned no entity.");
                mobs.Add(result!.Value);
            }
            foreach (var job in new[] { WardenHelper, Passenger, SecurityOfficer })
            {
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile);
                Assert.That(result, Is.Not.Null, $"{job} spawn returned no entity.");
                mobs.Add(result!.Value);
            }
        });

        await server.WaitAssertion(() =>
        {
            // First five mobs are pilots, sixth is the warden helper, the rest are other jobs.
            for (var i = 0; i < 5; i++)
            {
                var pilot = mobs[i];
                var pos = xformSys.GetWorldPosition(pilot);
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<TransformComponent>(pilot).GridUid, Is.EqualTo(setup.OutpostGrid),
                        "Pilot must spawn on the security outpost grid.");
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(pilot), Is.False,
                        "Pilot must not spawn in a cryo pod.");
                    Assert.That(setup.PilotPositions.Any(p => (p - pos).Length() < 0.01f), Is.True,
                        "Pilot must spawn on one of the pilot spawn points.");
                });
            }

            var warden = mobs[5];
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(warden).GridUid, Is.EqualTo(setup.OutpostGrid),
                    "Warden helper must spawn on the security outpost grid.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(warden), Is.False,
                    "Warden helper must not spawn in a cryo pod.");
                Assert.That((xformSys.GetWorldPosition(warden) - setup.WardenPosition).Length() < 0.01f, Is.True,
                    "Warden helper must spawn on the warden helper spawn point.");
            });

            foreach (var other in mobs.Skip(6))
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(other), Is.True,
                        "Other jobs must still spawn in a cryo pod.");
                    Assert.That(entMan.GetComponent<TransformComponent>(other).GridUid, Is.Not.EqualTo(setup.OutpostGrid),
                        "Other jobs must not spawn at the security outpost.");
                });
            }
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LateJoinPilotsSpawnAtSecurityOutpost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitAssertion(() => Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound)));

        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var spawning = server.System<StationSpawningSystem>();

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: true);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile);
                Assert.That(result, Is.Not.Null, "Pilot spawn returned no entity.");
                mobs.Add(result!.Value);
            }
            var warden = spawning.SpawnPlayerCharacterOnStation(setup.Station, WardenHelper, profile);
            Assert.That(warden, Is.Not.Null, "Warden helper spawn returned no entity.");
            mobs.Add(warden!.Value);
        });

        await server.WaitAssertion(() =>
        {
            foreach (var mob in mobs)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.EqualTo(setup.OutpostGrid),
                        "Pilots and warden helpers must spawn at the security outpost on late join.");
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.False,
                        "Pilots and warden helpers must not spawn in a cryo pod on late join.");
                });
            }
            Assert.That((xformSys.GetWorldPosition(mobs[^1]) - setup.WardenPosition).Length() < 0.01f, Is.True,
                "Warden helper must spawn on the warden helper spawn point.");
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PilotsFallBackToCryoWithoutSecurityOutpost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var spawning = server.System<StationSpawningSystem>();

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: false);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            foreach (var job in new[] { Pilot, WardenHelper })
            {
                for (var i = 0; i < 3; i++)
                {
                    var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile);
                    Assert.That(result, Is.Not.Null, $"{job} spawn returned no entity.");
                    mobs.Add(result!.Value);
                }
            }
        });

        await server.WaitAssertion(() =>
        {
            foreach (var mob in mobs)
            {
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.True,
                    "Pilots and warden helpers must fall back to cryo when the grid has no security outpost marker.");
            }
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid OutpostGrid, List<Vector2> PilotPositions, Vector2 WardenPosition)> CreateNfsdStation(
        TestPair pair,
        TestMapData map,
        bool withSecurityOutpost)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpostGrid = default;
        var pilotPositions = new List<Vector2>();
        var wardenPosition = Vector2.Zero;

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
            for (var x = -3; x <= 5; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(outpost.Owner, outpost.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            if (withSecurityOutpost)
                entMan.AddComponent<SecurityOutpostComponent>(outpostGrid);

            stationSys.AddGridToStation(station, outpostGrid);

            var pilotTiles = new[]
            {
                new Vector2i(0, 0),
                new Vector2i(1, 0),
                new Vector2i(2, 0),
                new Vector2i(0, 1),
                new Vector2i(1, 1),
            };
            foreach (var tile in pilotTiles)
            {
                var marker = entMan.SpawnEntity("SpawnPointPilot", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, tile));
                pilotPositions.Add(xformSys.GetWorldPosition(marker));
            }

            var wardenMarker = entMan.SpawnEntity("SpawnPointWardenHelper", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, new Vector2i(3, 0)));
            wardenPosition = xformSys.GetWorldPosition(wardenMarker);
        });

        return (station, outpostGrid, pilotPositions, wardenPosition);
    }
}
