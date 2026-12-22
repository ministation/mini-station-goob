// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server._Mini.Payroll;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared.GameTicking;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

// Tests inspect IFF flags directly to verify purchases apply vessel components.
#pragma warning disable RA0002

[TestFixture]
public sealed class ShipyardPurchaseTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: vessel
  id: TestShipyardVessel
  parent: BaseVessel
  name: Test Vessel
  description: A small shuttle used by shipyard tests.
  price: 1000
  category: Small
  group: Shipyard
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardBrokenVessel
  parent: BaseVessel
  name: Broken Test Vessel
  description: A vessel whose map file does not exist.
  price: 500
  category: Small
  group: Shipyard
  shuttlePath: /Maps/_NF/Shuttles/does_not_exist.yml

- type: vessel
  id: TestShipyardExpeditionVessel
  parent: BaseVessel
  name: Test Expedition Vessel
  description: A vessel listed at expedition shipyard consoles.
  price: 1000
  category: Large
  group: Expedition
  shuttlePath: /Maps/Shuttles/emergency_relic.yml
";

    [Test]
    public async Task ShipyardPrototypesTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var basic = protoMan.Index<EntityPrototype>("ComputerShipyard");
            var publicConsole = protoMan.Index<EntityPrototype>("ComputerShipyardPublic");
            var scrap = protoMan.Index<EntityPrototype>("ComputerShipyardScrap");
            var sr = protoMan.Index<EntityPrototype>("ComputerShipyardSr");
            var expedition = protoMan.Index<EntityPrototype>("ComputerShipyardExpedition");
            var tabletopExpedition = protoMan.Index<EntityPrototype>("ComputerTabletopShipyardExpedition");

            foreach (var proto in new[] { basic })
            {
                Assert.Multiple(() =>
                {
                    Assert.That(proto.TryGetComponent<ShipyardConsoleComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs ShipyardConsole");
                    Assert.That(proto.TryGetComponent<AccessReaderComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs AccessReader");
                    Assert.That(proto.TryGetComponent<ActivatableUIRequiresAccessComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs ActivatableUIRequiresAccess");
                    Assert.That(proto.TryGetComponent<ActivatableUIComponent>(out var activatable, compFact), Is.True,
                        $"{proto.ID} needs ActivatableUI");
                    Assert.That(activatable!.Key, Is.EqualTo(ShipyardConsoleUiKey.Shipyard),
                        $"{proto.ID} must use the shipyard UI key");
                    Assert.That(proto.TryGetComponent<UserInterfaceComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs UserInterface");
                });
            }

            foreach (var proto in new[] { publicConsole, scrap, sr, expedition, tabletopExpedition })
            {
                Assert.Multiple(() =>
                {
                    Assert.That(proto.TryGetComponent<ShipyardConsoleComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs ShipyardConsole");
                    Assert.That(proto.TryGetComponent<AccessReaderComponent>(out _, compFact), Is.False,
                        $"{proto.ID} must be public (no AccessReader)");
                    Assert.That(proto.TryGetComponent<ActivatableUIRequiresAccessComponent>(out _, compFact), Is.False,
                        $"{proto.ID} must be public (no ActivatableUIRequiresAccess)");
                    Assert.That(proto.TryGetComponent<ActivatableUIComponent>(out var activatable, compFact), Is.True,
                        $"{proto.ID} needs ActivatableUI");
                    Assert.That(activatable!.Key, Is.EqualTo(ShipyardConsoleUiKey.Shipyard),
                        $"{proto.ID} must use the shipyard UI key");
                    Assert.That(proto.TryGetComponent<UserInterfaceComponent>(out _, compFact), Is.True,
                        $"{proto.ID} needs UserInterface");
                });
            }

            Assert.That(scrap.TryGetComponent<ShipyardConsoleComponent>(out var scrapComp, compFact), Is.True);
            Assert.That(scrapComp!.Groups, Does.Contain(VesselGroup.Scrap));
            Assert.That(sr.TryGetComponent<ShipyardConsoleComponent>(out var srComp, compFact), Is.True);
            Assert.That(srComp!.Groups, Does.Contain(VesselGroup.Sr));
            Assert.That(expedition.TryGetComponent<ShipyardConsoleComponent>(out var expeditionComp, compFact), Is.True);
            Assert.That(expeditionComp!.Groups, Does.Contain(VesselGroup.Expedition));
            Assert.That(tabletopExpedition.TryGetComponent<ShipyardConsoleComponent>(out var tabletopComp, compFact), Is.True);
            Assert.That(tabletopComp!.Groups, Does.Contain(VesselGroup.Expedition));

            // Abstract prototypes are not instantiated/indexed in this engine version; verify inheritance
            // through TestShipyardVessel, which inherits BaseVessel.
            var vessel = protoMan.Index<VesselPrototype>("TestShipyardVessel");
            var expeditionVessel = protoMan.Index<VesselPrototype>("TestShipyardExpeditionVessel");
            Assert.Multiple(() =>
            {
                Assert.That(vessel.Abstract, Is.False);
                Assert.That(vessel.Price, Is.EqualTo(1000));
                Assert.That(vessel.Group, Is.EqualTo(VesselGroup.Shipyard));
                Assert.That(expeditionVessel.Group, Is.EqualTo(VesselGroup.Expedition));
                Assert.That(vessel.AddComponents.TryGetValue("IFF", out var iffEntry), Is.True,
                    "BaseVessel must add IFF to vessels");
                Assert.That(iffEntry.Component, Is.InstanceOf<IFFComponent>());
                Assert.That((((IFFComponent) iffEntry.Component!).Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True,
                    "BaseVessel IFF must mark the grid as a player shuttle");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipyardPurchaseAndRefundTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var cargo = server.System<CargoSystem>();
        var stationSystem = server.System<StationSystem>();

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        StationBankAccountComponent bank = default!;
        ShipyardConsoleComponent consoleComp = default!;
        AccessComponent access = default!;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            stationSystem.AddGridToStation(station, grid);
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);

            console = entMan.SpawnEntity("ComputerShipyard", new EntityCoordinates(grid, 0.5f, 0.5f));
            consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            access = entMan.EnsureComponent<AccessComponent>(actor);
            access.Tags.Add("Cargo");
        });

        await server.WaitAssertion(() =>
        {
            var mapSystem = entMan.System<SharedMapSystem>();

            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var credits = 5000;
            int Balance() => credits;
            void Pay(int priceToPay, Func<bool> deliver)
            {
                if (credits < priceToPay)
                    return;
                credits -= priceToPay;
                if (!deliver())
                    credits += priceToPay;
            }
            void SetBalance(int amount) => credits = amount;
            int GridCount() => mapSystem.GetAllGrids(map.MapId).Count();
            void Purchase(string vesselId)
            {
                var msg = new ShipyardConsolePurchaseMessage(vesselId) { Actor = actor };
                yard.Order((console, entMan.GetComponent<ShipyardConsoleComponent>(console)), actor, buyer,
                    msg, () => true, Pay);
            }

            var gridsBefore = GridCount();
            Assert.That(Balance(), Is.EqualTo(5000));

            // Successful purchase: debits the buyer and docks a shuttle.
            Purchase("TestShipyardVessel");

            Assert.That(Balance(), Is.EqualTo(4000), "Purchase must debit the buyer");
            Assert.That(GridCount(), Is.EqualTo(gridsBefore + 1), "Purchase must spawn one shuttle grid");

            var shuttleGrid = mapSystem.GetAllGrids(map.MapId)
                .Select(g => g.Owner)
                .Single(g => g != map.Grid.Owner);

            Assert.That(entMan.HasComponent<ShuttleComponent>(shuttleGrid), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(shuttleGrid).MapID, Is.EqualTo(map.MapId),
                "Purchased shuttle must end up on the station map");
            Assert.That(entMan.TryGetComponent<IFFComponent>(shuttleGrid, out var iff), Is.True);
            Assert.That((iff!.Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True,
                "Vessel AddComponents must be applied to the shuttle");

            // Repeated purchase within the cooldown must be ignored.
            Purchase("TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(4000), "Cooldown must prevent a second debit");
            Assert.That(GridCount(), Is.EqualTo(gridsBefore + 1), "Cooldown must prevent a second shuttle");

            // Insufficient funds must not charge or spawn anything.
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            buyer = Guid.NewGuid();
            SetBalance(500);
            Purchase("TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(500), "Insufficient funds must not change the balance");
            Assert.That(GridCount(), Is.EqualTo(gridsBefore + 1), "Insufficient funds must not spawn a shuttle");

            // Missing access must not charge or spawn anything.
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            SetBalance(5000);
            access.Tags.Clear();
            Purchase("TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(5000), "Access denial must not change the balance");
            Assert.That(GridCount(), Is.EqualTo(gridsBefore + 1), "Access denial must not spawn a shuttle");

            // Failed grid load must refund the full price.
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            access.Tags.Add("Command");
            Purchase("TestShipyardBrokenVessel");
            Assert.That(Balance(), Is.EqualTo(5000), "Failed load must refund the full price");
            Assert.That(GridCount(), Is.EqualTo(gridsBefore + 1), "Failed load must not leave a shuttle grid");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PublicAndExpeditionConsolesPurchaseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var cargo = server.System<CargoSystem>();
        var stationSystem = server.System<StationSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid consolePublic = default;
        EntityUid consoleExpedition = default;
        EntityUid actor = default;
        EntityUid outpostGrid = default;
        MapId outpostMapId = default;
        StationBankAccountComponent bank = default!;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            // Keep the main station grid larger than the outpost grid so it stays the largest grid.
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));

            mapSystem.CreateMap(out outpostMapId);
            var outpost = mapSystem.CreateGridEntity(outpostMapId);
            outpostGrid = outpost.Owner;
            mapSystem.SetTile(outpost.Owner, outpost.Comp, Vector2i.Zero, new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            stationSystem.AddGridToStation(station, outpostGrid);
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);

            consolePublic = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            consoleExpedition = entMan.SpawnEntity("ComputerTabletopShipyardExpedition", new EntityCoordinates(outpostGrid, 0.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var credits = 5000;
            int Balance() => credits;
            void Pay(int priceToPay, Func<bool> deliver)
            {
                if (credits < priceToPay)
                    return;
                credits -= priceToPay;
                if (!deliver())
                    credits += priceToPay;
            }
            void Purchase(EntityUid console, string vesselId)
            {
                var msg = new ShipyardConsolePurchaseMessage(vesselId) { Actor = actor };
                yard.Order((console, entMan.GetComponent<ShipyardConsoleComponent>(console)), actor, buyer,
                    msg, () => true, Pay);
            }

            var stationData = entMan.GetComponent<StationDataComponent>(station);
            Assert.That(stationSystem.GetLargestGrid((station, stationData)), Is.EqualTo(map.Grid.Owner),
                "Main station grid must be the largest grid for this test");
            Assert.That(Balance(), Is.EqualTo(5000));

            // Public console buys without Cargo access and docks to the main (largest) station grid.
            Purchase(consolePublic, "TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(4000));
            Assert.That(mapSystem.GetAllGrids(map.MapId).Count(), Is.EqualTo(2),
                "Public purchase must add one shuttle grid to the main map");
            Assert.That(entMan.HasComponent<AccessReaderComponent>(consolePublic), Is.False);
            Assert.That(entMan.HasComponent<ActivatableUIRequiresAccessComponent>(consolePublic), Is.False);

            // Expedition tabletop console buys a group: Expedition vessel without access
            // and docks the shuttle to the outpost grid the console stands on.
            Purchase(consoleExpedition, "TestShipyardExpeditionVessel");
            Assert.That(Balance(), Is.EqualTo(3000));
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000));
            Assert.That(mapSystem.GetAllGrids(outpostMapId).Count(), Is.EqualTo(2),
                "Expedition purchase must add one shuttle grid to the outpost map");

            var shuttleGrid = mapSystem.GetAllGrids(outpostMapId)
                .Select(g => g.Owner)
                .Single(g => g != outpostGrid);

            Assert.That(entMan.HasComponent<ShuttleComponent>(shuttleGrid), Is.True);
            Assert.That(stationSystem.GetOwningStation(shuttleGrid), Is.EqualTo(station),
                "Expedition consoles need the purchasing station to resolve missions");
            Assert.That(entMan.GetComponent<TransformComponent>(shuttleGrid).MapID, Is.EqualTo(outpostMapId),
                "Expedition shuttle must dock to the console's outpost grid map");
            Assert.That(entMan.TryGetComponent<IFFComponent>(shuttleGrid, out var iff), Is.True);
            Assert.That((iff!.Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True);
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(outpostMapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PublicShipyardDebitsPersonalWallet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            InLobby = true,
        });

        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitPost(() =>
        {
            ticker.SetGamePreset("Sandbox");
            ticker.ClearGameRules();
            ticker.ToggleReadyAll(true);
            ticker.StartRound(force: true);
        });

        await PoolManager.WaitUntil(server,
            () => ticker.RunLevel == GameRunLevel.InRound && pair.Player?.AttachedEntity != null,
            maxTicks: 600);

        var session = pair.Player!;
        Assert.That(session.AttachedEntity, Is.Not.Null, "The round-start player must control a mob.");
        var mob = session.AttachedEntity!.Value;

        var db = server.ResolveDependency<IServerDbManager>();
        var user = session.UserId.UserId;
        var initial = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(initial?.Credits, Is.EqualTo(4000));
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var cargo = server.System<CargoSystem>();
        EntityUid station = default;
        StationBankAccountComponent bank = default!;
        var map = await pair.CreateTestMap();
        var mapId = map.MapId;
        var grids = 0;
        await server.WaitAssertion(() =>
        {
            station = entities.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            entities.EnsureComponent<StationDataComponent>(station);
            bank = entities.EnsureComponent<StationBankAccountComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            server.System<SharedTransformSystem>().SetCoordinates(mob, coords);
            var console = entities.SpawnEntity("ComputerShipyardPublic", coords);
            Assert.That(server.System<PayrollSystem>().CanUseShipyard(mob, console, out var owner), Is.True);
            Assert.That(owner, Is.EqualTo(user));
            grids = maps.GetAllGrids(mapId).Count();
            var msg = new ShipyardConsolePurchaseMessage("TestShipyardVessel") { Actor = mob };
            entities.EventBus.RaiseLocalEvent(console, msg);
        });

        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > grids, maxTicks: 600);
        var after = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(after?.Credits, Is.EqualTo(3000));
        await server.WaitAssertion(() =>
        {
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000));
        });
        await pair.CleanReturnAsync();
    }
}
