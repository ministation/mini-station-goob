// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.IntegrationTests.Pair;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Spawn;

[TestFixture]
public sealed class CryoSpawnTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    [Test]
    public async Task RoundStartSpawnsInCryoPods()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var (station, pod) = await CreateCryoStation(pair, map, "CryogenicSleepUnitSpawner", fillAdjacentTiles: true);
        HumanoidCharacterProfile profile = default!;
        await pair.Server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mob1 = await SpawnPlayer(pair, station, profile);
        var mob2 = await SpawnPlayer(pair, station, profile);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            var pod1 = AssertInCryoPod(pair, mob1);
            var pod2 = AssertInCryoPod(pair, mob2);

            Assert.Multiple(() =>
            {
                Assert.That(pod1, Is.EqualTo(pod), "First roundstart player should use the mapped cryo pod.");
                Assert.That(pod2, Is.Not.EqualTo(pod1), "Second roundstart player should get a temporary cryo pod.");
                Assert.That(entMan.HasComponent<CryostorageComponent>(pod2), Is.True);
                Assert.That(entMan.HasComponent<TemporaryCryoPodComponent>(pod2), Is.True);

                // Cables and markers on the adjacent tiles must not count as occupied floor.
                var mapSys = pair.Server.System<SharedMapSystem>();
                var grid = map.Grid;
                var pod2Tile = mapSys.TileIndicesFor(grid.Owner, grid.Comp, entMan.GetComponent<TransformComponent>(pod2).Coordinates);
                Assert.That(Math.Max(Math.Abs(pod2Tile.X), Math.Abs(pod2Tile.Y)), Is.EqualTo(1),
                    "Temporary cryo pod should be placed on an adjacent floor tile despite sub-floor cables.");
            });
        });

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RoundStartUsesLateJoinOnlyCryoPods()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        // Maps such as bagel only ship a LateJoin cryo spawner; roundstart must still use cryo.
        var (station, pod) = await CreateCryoStation(pair, map, "CryogenicSleepUnitSpawnerLateJoin");
        HumanoidCharacterProfile profile = default!;
        await pair.Server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mob1 = await SpawnPlayer(pair, station, profile);
        var mob2 = await SpawnPlayer(pair, station, profile);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            var pod1 = AssertInCryoPod(pair, mob1);
            var pod2 = AssertInCryoPod(pair, mob2);

            Assert.Multiple(() =>
            {
                Assert.That(pod1, Is.EqualTo(pod));
                Assert.That(pod2, Is.Not.EqualTo(pod1));
                Assert.That(entMan.HasComponent<TemporaryCryoPodComponent>(pod2), Is.True);
            });
        });

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LateJoinSpawnsInCryoPodsWithoutArrivalsShuttle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();

        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(server.CfgMan.GetCVar(CCVars.ArrivalsShuttles), Is.False);
            Assert.That(server.System<ArrivalsSystem>().Enabled, Is.False);
            Assert.That(server.EntMan.Count<ArrivalsSourceComponent>(), Is.Zero, "Arrivals terminal should not be spawned.");
            Assert.That(server.EntMan.Count<ArrivalsShuttleComponent>(), Is.Zero, "Arrivals shuttle should not be spawned.");
        });

        var map = await pair.CreateTestMap();
        var (station, pod) = await CreateCryoStation(pair, map, "CryogenicSleepUnitSpawnerLateJoin");
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mob1 = await SpawnPlayer(pair, station, profile);
        var mob2 = await SpawnPlayer(pair, station, profile);

        EntityUid tempPod = default;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var pod1 = AssertInCryoPod(pair, mob1);
            tempPod = AssertInCryoPod(pair, mob2);

            Assert.Multiple(() =>
            {
                Assert.That(pod1, Is.EqualTo(pod));
                Assert.That(tempPod, Is.Not.EqualTo(pod1));
                Assert.That(entMan.HasComponent<TemporaryCryoPodComponent>(tempPod), Is.True);
            });
        });

        // Exiting the temporary pod must remove it; the mapped pod stays.
        await server.WaitPost(() =>
        {
            var containerSys = server.System<SharedContainerSystem>();
            Assert.That(containerSys.RemoveEntity(tempPod, mob2), Is.True);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            Assert.That(entMan.Deleted(tempPod), Is.True, "Empty temporary cryo pod should be deleted.");
            Assert.That(entMan.EntityExists(pod), Is.True, "Mapped cryo pod must stay after being emptied.");
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid Pod)> CreateCryoStation(
        TestPair pair,
        TestMapData map,
        string podPrototype,
        bool fillAdjacentTiles = false)
    {
        var server = pair.Server;
        var mapSys = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var entMan = server.EntMan;
        var stationSys = server.System<StationSystem>();
        EntityUid station = default;
        EntityUid pod = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                {
                    mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
                }
            }

            // Spawn the station directly to skip StationPostInitEvent side effects (cargo/grid variation)
            // on this tiny test grid.
            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSys.AddGridToStation(station, grid.Owner);
            pod = entMan.SpawnEntity(podPrototype, mapSys.GridTileToLocal(grid.Owner, grid.Comp, new Vector2i(0, 0)));

            if (fillAdjacentTiles)
            {
                // Real station floors are full of anchored sub-floor cables and map markers.
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = -1; y <= 1; y++)
                    {
                        if (x == 0 && y == 0)
                            continue;

                        var tile = new Vector2i(x, y);
                        var coords = mapSys.GridTileToLocal(grid.Owner, grid.Comp, tile);
                        entMan.SpawnEntity("CableApcExtension", coords);
                        if (x == 1 && y == 1)
                            entMan.SpawnEntity("AtmosFixAirMarker", coords);
                    }
                }
            }
        });

        return (station, pod);
    }

    private static async Task<EntityUid> SpawnPlayer(TestPair pair, EntityUid station, HumanoidCharacterProfile profile)
    {
        var server = pair.Server;
        var spawning = server.System<StationSpawningSystem>();
        EntityUid mob = default;

        await server.WaitPost(() =>
        {
            var result = spawning.SpawnPlayerCharacterOnStation(station, Passenger, profile);
            Assert.That(result, Is.Not.Null, "Player spawn returned no entity.");
            mob = result!.Value;
        });

        return mob;
    }

    private static EntityUid AssertInCryoPod(TestPair pair, EntityUid mob)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var containerSys = server.System<SharedContainerSystem>();
        var xform = entMan.GetComponent<TransformComponent>(mob);
        var pod = xform.ParentUid;

        Assert.That(pod, Is.Not.EqualTo(EntityUid.Invalid), "Player is not inside any container.");
        Assert.That(entMan.HasComponent<CryostorageComponent>(pod), Is.True, "Player is not inside a cryo pod.");
        var cryo = entMan.GetComponent<CryostorageComponent>(pod);
        Assert.That(containerSys.TryGetContainer(pod, cryo.ContainerId, out var container), Is.True);
        Assert.That(container!.Contains(mob), Is.True, "Player is not in the cryo pod's storage container.");
        Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.True, "Cryostorage did not register the spawned player.");
        return pod;
    }
}
