// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Bed.Cryostorage;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CCVar;
using Content.Shared.Containers;
using Content.Shared.Movement.Events;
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
    public async Task RoundStartSpawnsMultiplePlayersInOneCryoPod()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var (station, pod) = await CreateCryoStation(pair, map, "CryogenicSleepUnitSpawner");
        HumanoidCharacterProfile profile = default!;
        await pair.Server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var cryoPodsBefore = 0;
        await pair.Server.WaitPost(() => cryoPodsBefore = pair.Server.EntMan.Count<CryostorageComponent>());

        const int playerCount = 4;
        var mobs = await SpawnPlayers(pair, station, profile, playerCount);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            Assert.That(entMan.Count<CryostorageComponent>(), Is.EqualTo(cryoPodsBefore),
                "Spawning players must not create additional cryo pods.");

            foreach (var mob in mobs)
                Assert.That(AssertInCryoPod(pair, mob), Is.EqualTo(pod), "Every player should share the mapped cryo pod.");

            var container = GetCryoStorage(pair, pod);
            Assert.Multiple(() =>
            {
                Assert.That(container.ContainedEntities.Count, Is.EqualTo(playerCount));
                Assert.That(entMan.GetComponent<CryostorageComponent>(pod).StoredPlayers, Is.Empty,
                    "Live occupants must not be listed as paused cryo players.");
            });
        });

        // Removing one occupant must keep both the pod and the other occupants.
        await pair.Server.WaitPost(() =>
        {
            var containerSys = pair.Server.System<SharedContainerSystem>();
            Assert.That(containerSys.RemoveEntity(pod, mobs[0]), Is.True);
        });
        await pair.Server.WaitRunTicks(2);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityExists(pod), Is.True, "Mapped cryo pod must stay when one occupant leaves.");
                Assert.That(entMan.Count<CryostorageComponent>(), Is.EqualTo(cryoPodsBefore));
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mobs[0]), Is.False,
                    "Removed player should no longer be marked as cryostorage-contained.");
            });

            for (var i = 1; i < mobs.Count; i++)
                Assert.That(AssertInCryoPod(pair, mobs[i]), Is.EqualTo(pod), "Remaining occupants should stay in the pod.");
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

        var cryoPodsBefore = 0;
        await pair.Server.WaitPost(() => cryoPodsBefore = pair.Server.EntMan.Count<CryostorageComponent>());

        const int playerCount = 3;
        var mobs = await SpawnPlayers(pair, station, profile, playerCount);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            Assert.That(entMan.Count<CryostorageComponent>(), Is.EqualTo(cryoPodsBefore),
                "Spawning players must not create additional cryo pods.");

            foreach (var mob in mobs)
                Assert.That(AssertInCryoPod(pair, mob), Is.EqualTo(pod), "Every roundstart player should share the cryo pod.");

            Assert.That(GetCryoStorage(pair, pod).ContainedEntities.Count, Is.EqualTo(playerCount));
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

        var cryoPodsBefore = 0;
        await server.WaitPost(() => cryoPodsBefore = server.EntMan.Count<CryostorageComponent>());

        const int playerCount = 4;
        var mobs = await SpawnPlayers(pair, station, profile, playerCount);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            Assert.That(entMan.Count<CryostorageComponent>(), Is.EqualTo(cryoPodsBefore),
                "Spawning players must not create additional cryo pods.");

            foreach (var mob in mobs)
                Assert.That(AssertInCryoPod(pair, mob), Is.EqualTo(pod), "Every late-join player should share the cryo pod.");

            Assert.That(GetCryoStorage(pair, pod).ContainedEntities.Count, Is.EqualTo(playerCount));
        });

        // Movement input must eject only the moving player.
        await server.WaitPost(() =>
        {
            var ev = new ContainerRelayMovementEntityEvent(mobs[1]);
            server.EntMan.EventBus.RaiseLocalEvent(pod, ref ev);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityExists(pod), Is.True, "Cryo pod must stay after an occupant leaves by moving.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mobs[1]), Is.False,
                    "Player that exited by moving should stop being cryostorage-contained.");
                Assert.That(GetCryoStorage(pair, pod).ContainedEntities.Count, Is.EqualTo(playerCount - 1));
            });

            for (var i = 0; i < mobs.Count; i++)
            {
                if (i == 1)
                    continue;

                Assert.That(AssertInCryoPod(pair, mobs[i]), Is.EqualTo(pod), "Other occupants should stay in the pod.");
            }
        });

        // Drag-inserting the player back into the occupied pod must still work.
        await server.WaitPost(() =>
        {
            var container = GetCryoStorage(pair, pod);
            var dragInsert = server.System<DragInsertContainerSystem>();
            Assert.That(dragInsert.Insert(mobs[1], mobs[1], pod, container), Is.True,
                "Dragging a player into an occupied cryo pod should succeed.");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(GetCryoStorage(pair, pod).ContainedEntities.Count, Is.EqualTo(playerCount));
            foreach (var mob in mobs)
                Assert.That(AssertInCryoPod(pair, mob), Is.EqualTo(pod), "Re-inserted player should share the pod again.");
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EnteringCryostorageKeepsOtherOccupantsInSharedPod()
    {
        await using var pair = await PoolManager.GetServerClient();
        var map = await pair.CreateTestMap();
        var (station, pod) = await CreateCryoStation(pair, map, "CryogenicSleepUnitSpawner");
        HumanoidCharacterProfile profile = default!;
        await pair.Server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var cryoPodsBefore = 0;
        await pair.Server.WaitPost(() => cryoPodsBefore = pair.Server.EntMan.Count<CryostorageComponent>());

        const int playerCount = 3;
        var mobs = await SpawnPlayers(pair, station, profile, playerCount);

        await pair.Server.WaitPost(() =>
        {
            var entMan = pair.Server.EntMan;
            var cryoSystem = pair.Server.System<CryostorageSystem>();
            var contained = entMan.GetComponent<CryostorageContainedComponent>(mobs[1]);
            cryoSystem.HandleEnterCryostorage((mobs[1], contained), null);
        });
        await pair.Server.WaitRunTicks(2);

        await pair.Server.WaitAssertion(() =>
        {
            var entMan = pair.Server.EntMan;
            var cryoSystem = pair.Server.System<CryostorageSystem>();
            var cryo = entMan.GetComponent<CryostorageComponent>(pod);
            var container = GetCryoStorage(pair, pod);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityExists(pod), Is.True, "Shared cryo pod must stay after one occupant enters cryostorage.");
                Assert.That(entMan.Count<CryostorageComponent>(), Is.EqualTo(cryoPodsBefore));
                Assert.That(container.ContainedEntities.Count, Is.EqualTo(playerCount - 1),
                    "Entering cryostorage must not eject the other occupants.");
                Assert.That(cryo.StoredPlayers, Does.Contain(mobs[1]));
                Assert.That(cryo.StoredPlayers.Count, Is.EqualTo(1));
                Assert.That(cryoSystem.IsInPausedMap(mobs[1]), Is.True);
            });

            for (var i = 0; i < mobs.Count; i++)
            {
                if (i == 1)
                    continue;

                Assert.That(AssertInCryoPod(pair, mobs[i]), Is.EqualTo(pod), "Other occupants should stay in the pod.");
            }
        });

        await pair.Server.WaitPost(() => pair.Server.EntMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid Pod)> CreateCryoStation(
        TestPair pair,
        TestMapData map,
        string podPrototype)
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
        });

        return (station, pod);
    }

    private static async Task<List<EntityUid>> SpawnPlayers(
        TestPair pair,
        EntityUid station,
        HumanoidCharacterProfile profile,
        int count)
    {
        var mobs = new List<EntityUid>(count);
        for (var i = 0; i < count; i++)
            mobs.Add(await SpawnPlayer(pair, station, profile));

        return mobs;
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

    private static BaseContainer GetCryoStorage(TestPair pair, EntityUid pod)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var containerSys = server.System<SharedContainerSystem>();
        var cryo = entMan.GetComponent<CryostorageComponent>(pod);
        Assert.That(containerSys.TryGetContainer(pod, cryo.ContainerId, out var container), Is.True);
        return container!;
    }

    private static EntityUid AssertInCryoPod(TestPair pair, EntityUid mob)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var xform = entMan.GetComponent<TransformComponent>(mob);
        var pod = xform.ParentUid;

        Assert.That(pod, Is.Not.EqualTo(EntityUid.Invalid), "Player is not inside any container.");
        Assert.That(entMan.HasComponent<CryostorageComponent>(pod), Is.True, "Player is not inside a cryo pod.");
        var container = GetCryoStorage(pair, pod);
        Assert.That(container.Contains(mob), Is.True, "Player is not in the cryo pod's storage container.");
        Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.True, "Cryostorage did not register the spawned player.");
        return pod;
    }
}
