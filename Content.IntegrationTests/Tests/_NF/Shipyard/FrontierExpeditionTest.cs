// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.GameTicking;
using Content.Server.Salvage.Expeditions;
using Content.Server.Station.Systems;
using Content.Server._NF.Shipyard.Systems;
using Content.Server._NF.Salvage.Expeditions;
using Content.Server._NF.Salvage.Expeditions.Structure;
using Content.Shared.GameTicking;
using Content.Shared.Salvage;
using Content.Shared.Salvage.Expeditions;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared._NF.CCVar;
using Content.Shared._NF.Shuttles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class FrontierExpeditionTest
{
    [TestCase(SalvageMissionType.Destruction, "NFModerate", 42)]
    [TestCase(SalvageMissionType.Elimination, "NFExtreme", 38)]
    public async Task MissionRoundTrip(SalvageMissionType kind, string difficulty, int seed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var em = server.ResolveDependency<IEntityManager>();
        await server.WaitPost(() =>
        {
            // Exercise the default timings on one route. Shorten travel only on the others.
            if (seed != 42)
                server.CfgMan.SetCVar(NFCCVars.SalvageExpeditionTravelTime, 2f);
        });
        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound);
        var map = await pair.CreateTestMap();
        EntityUid ship = default;
        EntityUid console = default;
        EntityUid remote = default;
        SalvageExpeditionDataComponent data = default!;
        await server.WaitAssertion(() =>
        {
            var station = em.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            em.EnsureComponent<StationDataComponent>(station);
            data = em.EnsureComponent<SalvageExpeditionDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);
            remote = em.SpawnEntity("ComputerExpeditionConsole", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/Shuttles/Expedition/aegis.yml"),
                out var grid, offset: new Vector2(500, 500)), Is.True);
            ship = grid!.Value.Owner;
            server.System<StationSystem>().AddGridToStation(station, ship);
            var drive = em.GetComponent<FTLDriveComponent>(ship);
            if (seed != 42)
                drive.Data.ArrivalTime = 1f;
            console = em.EntityQuery<SalvageExpeditionConsoleComponent>().Single(c =>
                em.GetComponent<TransformComponent>(c.Owner).GridUid == ship).Owner;
        });
        await PoolManager.WaitUntil(server, () => data.Missions.Count > 0);
        await server.WaitAssertion(() =>
        {
            var mission = data.Missions.Values.First(m => m.Difficulty == difficulty);
            mission.Seed = seed;
            mission.MissionType = kind;
            em.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = mission.Index });
            Assert.That(data.Claimed, Is.True);
        });
        await PoolManager.WaitUntil(server, () => data.CanFinish || !data.Claimed, 6000, 10);
        SalvageExpeditionComponent expedition = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(data.CanFinish, Is.True, "Mission generation or FTL failed");
            em.EventBus.RaiseLocalEvent(remote, new FinishSalvageMessage());
            Assert.That(data.CanFinish, Is.True, "A remote console must not consume the early return");
            var destination = em.GetComponent<TransformComponent>(ship).MapUid!.Value;
            expedition = em.GetComponent<SalvageExpeditionComponent>(destination);
            var targets = kind == SalvageMissionType.Destruction
                ? em.GetComponent<SalvageDestructionExpeditionComponent>(destination).Structures
                : em.GetComponent<SalvageEliminationExpeditionComponent>(destination).Megafauna;
            Assert.That(targets, Is.Not.Empty);
            foreach (var target in targets.ToArray())
                em.DeleteEntity(target);
        });
        await PoolManager.WaitUntil(server, () => expedition.Completed);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<FTLComponent>(ship), Is.True, "Arrival cooldown should still be active");
            em.EventBus.RaiseLocalEvent(console, new FinishSalvageMessage());
            Assert.That(data.CanFinish, Is.False);
        });
        await PoolManager.WaitUntil(server, () => !data.Claimed && em.EntityExists(ship) &&
            em.GetComponent<TransformComponent>(ship).MapID == ticker.DefaultMap, 6000, 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(data.Cooldown, Is.True);
            em.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = data.Missions.Keys.First() });
            Assert.That(data.Claimed, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PurchasedShuttleAtLodgeCanLaunchExpedition()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var em = server.ResolveDependency<IEntityManager>();
        await server.WaitPost(() => server.CfgMan.SetCVar(NFCCVars.SalvageExpeditionTravelTime, 1f));
        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound);
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var loader = server.System<MapLoaderSystem>();
        EntityUid lodge = default;
        EntityUid shipConsole = default;
        SalvageExpeditionDataComponent data = default!;
        await server.WaitAssertion(() =>
        {
            var station = em.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            em.EnsureComponent<StationDataComponent>(station);
            data = em.EnsureComponent<SalvageExpeditionDataComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);

            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/lodge.yml"),
                out var lodgeGrid, offset: new Vector2(500, 500)), Is.True);
            lodge = lodgeGrid!.Value.Owner;
            stations.AddGridToStation(station, lodge);

            var shipyardConsole = em.EntityQuery<ShipyardConsoleComponent>()
                .First(c => em.GetComponent<TransformComponent>(c.Owner).GridUid == lodge &&
                            em.GetComponent<MetaDataComponent>(c.Owner).EntityPrototype?.ID == "ComputerTabletopShipyardExpedition")
                .Owner;
            var actor = em.SpawnEntity("MobHuman", new EntityCoordinates(lodge, 15.5f, 11.5f));
            var msg = new ShipyardConsolePurchaseMessage("Charon") { Actor = actor };
            server.System<ShipyardSystem>().Order(
                (shipyardConsole, em.GetComponent<ShipyardConsoleComponent>(shipyardConsole)),
                actor, Guid.NewGuid(), msg, () => true, (_, deliver) => deliver());
        });
        await PoolManager.WaitUntil(server, () => mapSystem.GetAllGrids(map.MapId).Count() >= 3, 6000, 10);
        await server.WaitAssertion(() =>
        {
            var ship = mapSystem.GetAllGrids(map.MapId)
                .Select(g => g.Owner)
                .Single(g => g != map.Grid.Owner && g != lodge);
            shipConsole = em.EntityQuery<SalvageExpeditionConsoleComponent>()
                .Single(c => em.GetComponent<TransformComponent>(c.Owner).GridUid == ship).Owner;
        });
        await PoolManager.WaitUntil(server, () => data.Missions.Count > 0, 6000, 10);
        await server.WaitAssertion(() =>
        {
            em.EventBus.RaiseLocalEvent(shipConsole, new ClaimSalvageMessage { Index = data.Missions.Keys.First() });
            Assert.That(data.Claimed, Is.True,
                "A shuttle docked at the expedition lodge must be able to launch an expedition");
        });
        await PoolManager.WaitUntil(server, () => data.CanFinish || !data.Claimed, 6000, 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(data.CanFinish, Is.True, "Docked shuttle must reach the expedition map");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SprinterAndLodgeUseExpeditionConsoles()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.ResolveDependency<IEntityManager>();
        var loader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            // Sprinter's full-size console must survive the Lavaland migration as an expedition console.
            mapSystem.CreateMap(out var shipMapId);
            Assert.That(loader.TryLoadGrid(shipMapId, new ResPath("/Maps/_NF/Shuttles/Expedition/sprinter.yml"),
                out var ship), Is.True);
            var shipGrid = ship!.Value.Owner;
            var shipConsoles = em.EntityQuery<SalvageExpeditionConsoleComponent>()
                .Where(c => em.GetComponent<TransformComponent>(c.Owner).GridUid == shipGrid)
                .ToList();
            Assert.That(shipConsoles, Has.Count.EqualTo(1),
                "Sprinter must have an expedition console, not a Lavaland mining shuttle console");
            var shipConsole = shipConsoles[0].Owner;
            Assert.That(em.GetComponent<MetaDataComponent>(shipConsole).EntityPrototype?.ID,
                Is.EqualTo("ComputerExpeditionConsole"));
            Assert.That(em.HasComponent<DockingConsoleComponent>(shipConsole), Is.False,
                "Sprinter's console must not be migrated to the Lavaland mining shuttle console");
            mapSystem.DeleteMap(shipMapId);

            // Frontier's lodge has no expedition console; one there could FTL the outpost.
            mapSystem.CreateMap(out var lodgeMapId);
            Assert.That(loader.TryLoadGrid(lodgeMapId, new ResPath("/Maps/_NF/POI/lodge.yml"),
                out var lodge), Is.True);
            var lodgeGrid = lodge!.Value.Owner;
            var hasLavalandConsole = false;
            var dockingConsoles = em.EntityQueryEnumerator<DockingConsoleComponent, TransformComponent>();
            while (dockingConsoles.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid != lodgeGrid)
                    continue;

                hasLavalandConsole = true;
                break;
            }
            Assert.That(hasLavalandConsole, Is.False, "Lodge must not have a Lavaland mining shuttle console");

            var hasExpeditionConsole = false;
            var expeditionConsoles = em.EntityQueryEnumerator<SalvageExpeditionConsoleComponent, TransformComponent>();
            while (expeditionConsoles.MoveNext(out _, out _, out var xform))
            {
                if (xform.GridUid != lodgeGrid)
                    continue;

                hasExpeditionConsole = true;
                break;
            }
            Assert.That(hasExpeditionConsole, Is.False,
                "Lodge must not have an expedition console that could FTL the outpost");
            mapSystem.DeleteMap(lodgeMapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SprinterConsoleLaunchesExpedition()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var em = server.ResolveDependency<IEntityManager>();
        await server.WaitPost(() => server.CfgMan.SetCVar(NFCCVars.SalvageExpeditionTravelTime, 1f));
        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound);
        var map = await pair.CreateTestMap();
        EntityUid station = default;
        EntityUid ship = default;
        EntityUid console = default;
        SalvageExpeditionDataComponent data = default!;
        await server.WaitAssertion(() =>
        {
            station = em.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            em.EnsureComponent<StationDataComponent>(station);
            data = em.EnsureComponent<SalvageExpeditionDataComponent>(station);
            var stationSystem = server.System<StationSystem>();
            stationSystem.AddGridToStation(station, map.Grid.Owner);

            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/Shuttles/Expedition/sprinter.yml"),
                out var grid, offset: new Vector2(500, 500)), Is.True);
            ship = grid!.Value.Owner;
            stationSystem.AddGridToStation(station, ship);
            em.GetComponent<FTLDriveComponent>(ship).Data.ArrivalTime = 1f;
            console = em.EntityQuery<SalvageExpeditionConsoleComponent>()
                .Single(c => em.GetComponent<TransformComponent>(c.Owner).GridUid == ship).Owner;
        });
        await PoolManager.WaitUntil(server, () => data.Missions.Count > 0);
        await server.WaitAssertion(() =>
        {
            var mission = data.Missions.Values.First();
            mission.Difficulty = "NFModerate";
            mission.MissionType = SalvageMissionType.Destruction;
            mission.Seed = 42;
            em.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = mission.Index });
            Assert.That(data.Claimed, Is.True);
        });
        await PoolManager.WaitUntil(server, () => data.CanFinish || !data.Claimed, 6000, 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(data.CanFinish, Is.True, "Sprinter console must launch an expedition");
            var shipXform = em.GetComponent<TransformComponent>(ship);
            Assert.That(shipXform.MapUid, Is.Not.Null);
            var expeditionMap = shipXform.MapUid!.Value;
            Assert.That(em.TryGetComponent<SalvageExpeditionComponent>(expeditionMap, out var expedition), Is.True,
                "Sprinter must FTL to the expedition map");
            Assert.That(expedition!.Station, Is.EqualTo(station));
        });
        await pair.CleanReturnAsync();
    }
}
