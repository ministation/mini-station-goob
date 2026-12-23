// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server._Mini.AntagTokens;
using Content.Server._Mini.Payroll;
using Content.Server._Mini.TypanWar;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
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
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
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
  id: TestShipyardVesselB
  parent: BaseVessel
  name: Test Vessel B
  description: A second small shuttle used by shipyard slot tests.
  price: 1000
  category: Small
  group: Shipyard
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardVesselC
  parent: BaseVessel
  name: Test Vessel C
  description: A third small shuttle used by shipyard slot tests.
  price: 1000
  category: Small
  group: Shipyard
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardVesselD
  parent: BaseVessel
  name: Test Vessel D
  description: A fourth small shuttle used by shipyard slot tests.
  price: 1000
  category: Small
  group: Shipyard
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardBrokenVessel
  parent: BaseVessel
  name: Broken Test Vessel
  description: A vessel whose map path is not a file.
  price: 500
  category: Small
  group: Shipyard
  shuttlePath: /Maps/_NF/Shuttles/

- type: vessel
  id: TestShipyardExpeditionVessel
  parent: BaseVessel
  name: Test Expedition Vessel
  description: A vessel listed at expedition shipyard consoles.
  price: 1000
  category: Large
  group: Expedition
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardSecurityVessel
  parent: BaseVessel
  name: Test Security Vessel
  description: A vessel listed at security shipyard consoles.
  price: 1000
  category: Small
  group: Security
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
            var security = protoMan.Index<EntityPrototype>("ComputerShipyardSecurity");
            var tabletopSecurity = protoMan.Index<EntityPrototype>("ComputerTabletopShipyardSecurity");
            var syndicate = protoMan.Index<EntityPrototype>("ComputerShipyardSyndicate");

            foreach (var proto in new[] { basic, security, tabletopSecurity })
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
            Assert.That(security.TryGetComponent<ShipyardConsoleComponent>(out var securityComp, compFact), Is.True);
            Assert.That(securityComp!.Groups, Does.Contain(VesselGroup.Security));
            Assert.That(securityComp.Groups, Does.Not.Contain(VesselGroup.Shipyard),
                "Security console must not sell general shipyard vessels");
            Assert.That(tabletopSecurity.TryGetComponent<ShipyardConsoleComponent>(out var tabletopSecurityComp, compFact), Is.True);
            Assert.That(tabletopSecurityComp!.Groups, Does.Contain(VesselGroup.Security));
            Assert.That(security.TryGetComponent<AccessReaderComponent>(out var securityReader, compFact), Is.True);
            Assert.That(securityReader!.AccessLists.SelectMany(x => x).Select(x => x.Id),
                Is.EquivalentTo(new[] { "Security", "HeadOfSecurity", "Armory", "Command" }),
                "Security console must require security or command access");
            Assert.That(tabletopSecurity.TryGetComponent<AccessReaderComponent>(out var tabletopSecurityReader, compFact), Is.True);
            Assert.That(tabletopSecurityReader!.AccessLists.SelectMany(x => x).Select(x => x.Id),
                Is.EquivalentTo(new[] { "Security", "HeadOfSecurity", "Armory", "Command" }),
                "Tabletop security console must inherit the same access requirements");

            // Tabletop and wallmount support consoles used by security shuttles and the NFSD outpost.
            foreach (var id in new[]
                     {
                         "ComputerTabletopCriminalRecords", "ComputerTabletopComms", "ComputerTabletopId",
                         "ComputerTabletopIFF", "ComputerTabletopAdvancedRadar", "ComputerWallmountAdvancedRadar",
                         "ComputerTabletopSurveillanceWirelessCameraMonitor", "ComputerTabletopMassMedia",
                         "ComputerAdvancedRadar", "ComputerBankATM", "ComputerTabletopBankATM",
                         "SuitStorageWallmountSec",
                     })
            {
                Assert.That(protoMan.TryIndex<EntityPrototype>(id, out _), Is.True, $"{id} must exist");
            }

            // All NFSD/DSBF shuttles are sold through the security group.
            var securityVessels = new (string Id, int Price)[]
            {
                ("Paladin", 34220), ("Hypnos", 35500), ("Templar", 24220), ("Prowler", 45000),
                ("Empress", 165000), ("Heimdall", 27000), ("Broadhead", 60000), ("Hospitaller", 28220),
                ("Cleric", 11800), ("Fighter", 9000), ("Rogue", 12200),
            };
            foreach (var (id, price) in securityVessels)
            {
                Assert.That(protoMan.TryIndex<VesselPrototype>(id, out var vesselProto), Is.True, $"{id} must exist");
                Assert.Multiple(() =>
                {
                    Assert.That(vesselProto!.Abstract, Is.False, id);
                    Assert.That(vesselProto.Group, Is.EqualTo(VesselGroup.Security), id);
                    Assert.That(vesselProto.Price, Is.EqualTo(price), id);
                    Assert.That(vesselProto.ShuttlePath.ToString().StartsWith("/Maps/_NF/Shuttles/Nfsd/"), Is.True, id);
                });
            }
            Assert.That(protoMan.EnumeratePrototypes<VesselPrototype>().Count(v =>
                    !v.Abstract && v.Group == VesselGroup.Security && v.ID != "TestShipyardSecurityVessel"),
                Is.EqualTo(securityVessels.Length), "Security group must contain exactly the 11 NFSD shuttles");

            // Syndicate (Taipan) shipyard console sells only Syndicate vessels for telecrystals.
            Assert.That(syndicate.TryGetComponent<ShipyardConsoleComponent>(out var syndicateComp, compFact), Is.True);
            Assert.That(syndicate.TryGetComponent<AccessReaderComponent>(out var syndicateReader, compFact), Is.True);
            Assert.That(syndicate.TryGetComponent<ActivatableUIRequiresAccessComponent>(out _, compFact), Is.True);
            Assert.That(basic.TryGetComponent<ShipyardConsoleComponent>(out var basicComp, compFact), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(basicComp!.Telecrystals, Is.False, "Regular station console must charge credits");
                Assert.That(publicConsole.TryGetComponent<ShipyardConsoleComponent>(out var publicComp, compFact), Is.True);
                Assert.That(publicComp!.Telecrystals, Is.False, "Public console must charge credits");
                Assert.That(syndicateComp!.Telecrystals, Is.True, "Taipan console must charge telecrystals");
                Assert.That(syndicateComp.Groups, Does.Contain(VesselGroup.Syndicate));
                Assert.That(syndicateComp.Groups, Does.Not.Contain(VesselGroup.Shipyard),
                    "Taipan console must not sell general shipyard vessels");
                Assert.That(syndicateComp.Groups, Is.EquivalentTo(new[] { VesselGroup.Syndicate }),
                    "Taipan console must only sell Syndicate vessels");
                Assert.That(syndicateReader!.AccessLists.SelectMany(x => x).Any(x => x.Id == "TypanCommand" || x.Id == "TypanCargo"), Is.True,
                    "Taipan console must require Typan command or cargo access");
            });

            var syndicateVessels = new (string Id, int Price, int TcPrice)[]
            {
                ("Infiltrator", 85000, 85), ("Hunter", 50000, 50), ("Swordfish", 45000, 45), ("Voltage", 55000, 55),
            };
            foreach (var (id, price, tcPrice) in syndicateVessels)
            {
                Assert.That(protoMan.TryIndex<VesselPrototype>(id, out var vesselProto), Is.True, $"{id} must exist");
                Assert.Multiple(() =>
                {
                    Assert.That(vesselProto!.Abstract, Is.False, id);
                    Assert.That(vesselProto.Group, Is.EqualTo(VesselGroup.Syndicate), id);
                    Assert.That(vesselProto.GetPrice(false), Is.EqualTo(price), id);
                    Assert.That(vesselProto.GetPrice(true), Is.EqualTo(tcPrice), id);
                });
            }
            Assert.That(protoMan.EnumeratePrototypes<VesselPrototype>().Count(v =>
                    !v.Abstract && v.Group == VesselGroup.Syndicate),
                Is.EqualTo(syndicateVessels.Length), "Syndicate group must contain exactly the 4 Syndicate shuttles");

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
            var donors = server.System<AntagTokenSystem>();
            var buyerId = new NetUserId(buyer);
            donors.SetSponsorLevelOverride(buyerId, 2);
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

            donors.SetSponsorLevelOverride(buyerId, null);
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
    [Test]
    public async Task SecurityConsolesPurchaseTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var stationSystem = server.System<StationSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid tabletopConsole = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            // Give the tabletop console a proper floor tile to stand on.
            mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(0, 1), new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);

            console = entMan.SpawnEntity("ComputerShipyardSecurity", new EntityCoordinates(grid, 0.5f, 0.5f));
            tabletopConsole = entMan.SpawnEntity("ComputerTabletopShipyardSecurity", new EntityCoordinates(grid, 0.5f, 1.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var donors = server.System<AntagTokenSystem>();
            var buyerId = new NetUserId(buyer);
            // The test buys a whole fleet to verify every security vessel offer.
            donors.SetSponsorLevelOverride(buyerId, 20);
            var credits = 1_000_000;
            int Balance() => credits;
            void Pay(int priceToPay, Func<bool> deliver)
            {
                if (credits < priceToPay)
                    return;
                credits -= priceToPay;
                if (!deliver())
                    credits += priceToPay;
            }
            IEnumerable<EntityUid> Grids() => mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner);
            void Purchase(EntityUid targetConsole, string vesselId)
            {
                var comp = entMan.GetComponent<ShipyardConsoleComponent>(targetConsole);
                comp.NextPurchaseTime = TimeSpan.Zero;
                var msg = new ShipyardConsolePurchaseMessage(vesselId) { Actor = actor };
                yard.Order((targetConsole, comp), actor, buyer, msg, () => true, Pay);
            }

            Assert.That(entMan.HasComponent<AccessReaderComponent>(console), Is.True);
            Assert.That(entMan.HasComponent<AccessReaderComponent>(tabletopConsole), Is.True);
            Assert.That(entMan.HasComponent<ActivatableUIRequiresAccessComponent>(console), Is.True);
            Assert.That(entMan.HasComponent<ActivatableUIRequiresAccessComponent>(tabletopConsole), Is.True);
            Assert.That(Balance(), Is.EqualTo(1_000_000));

            var access = entMan.GetComponent<AccessComponent>(actor);
            access.Tags.Clear();

            // A character without security or command access cannot buy security vessels.
            var gridsBeforeNoAccess = Grids().ToList();
            var balanceBeforeNoAccess = Balance();
            Purchase(console, "TestShipyardSecurityVessel");
            Purchase(tabletopConsole, "TestShipyardSecurityVessel");
            Assert.That(Balance(), Is.EqualTo(balanceBeforeNoAccess),
                "Security console must not charge without security or command access");
            Assert.That(Grids().Count(), Is.EqualTo(gridsBeforeNoAccess.Count),
                "Denied purchase must not spawn a shuttle");

            // Non-security access such as cargo does not unlock security consoles either.
            access.Tags.Add("Cargo");
            Purchase(console, "TestShipyardSecurityVessel");
            Assert.That(Balance(), Is.EqualTo(balanceBeforeNoAccess),
                "Cargo access must not unlock security shipyard consoles");
            Assert.That(Grids().Count(), Is.EqualTo(gridsBeforeNoAccess.Count),
                "Denied purchase must not spawn a shuttle");

            access.Tags.Clear();
            access.Tags.Add("Security");

            // Tabletop security console sells a security vessel and docks it to the station map.
            var gridsBeforeTabletop = Grids().ToList();
            var balanceBeforeTabletop = Balance();
            Purchase(tabletopConsole, "TestShipyardSecurityVessel");
            Assert.That(Balance(), Is.EqualTo(balanceBeforeTabletop - 1000),
                "Tabletop security console must charge the vessel price");
            var tabletopGrids = Grids().Except(gridsBeforeTabletop).ToArray();
            Assert.That(tabletopGrids.Length, Is.EqualTo(1),
                "Tabletop security console purchase must spawn one shuttle grid");
            Assert.That(entMan.HasComponent<ShuttleComponent>(tabletopGrids[0]), Is.True);
            Assert.That(entMan.GetComponent<TransformComponent>(tabletopGrids[0]).MapID, Is.EqualTo(map.MapId),
                "Tabletop security console shuttle must dock to the station map");

            // Standing security console sells every NFSD/DSBF security vessel.
            var securityVessels = new (string Id, int Price)[]
            {
                ("Paladin", 34220), ("Hypnos", 35500), ("Templar", 24220), ("Prowler", 45000),
                ("Empress", 165000), ("Heimdall", 27000), ("Broadhead", 60000), ("Hospitaller", 28220),
                ("Cleric", 11800), ("Fighter", 9000), ("Rogue", 12200),
            };
            foreach (var (vesselId, price) in securityVessels)
            {
                var gridsBefore = Grids().ToList();
                var balanceBefore = Balance();
                Purchase(console, vesselId);
                Assert.That(Balance(), Is.EqualTo(balanceBefore - price),
                    $"{vesselId} purchase must charge its price");
                var gridsAfter = Grids().ToList();
                Assert.That(gridsAfter.Count, Is.EqualTo(gridsBefore.Count + 1),
                    $"{vesselId} purchase must spawn one shuttle grid");
                var shuttleGrid = gridsAfter.Except(gridsBefore).Single();
                Assert.That(entMan.HasComponent<ShuttleComponent>(shuttleGrid), Is.True,
                    $"{vesselId} must spawn a shuttle grid");
                Assert.That(entMan.GetComponent<TransformComponent>(shuttleGrid).MapID, Is.EqualTo(map.MapId),
                    $"{vesselId} must dock to the station map");
                Assert.That(entMan.TryGetComponent<IFFComponent>(shuttleGrid, out var iff), Is.True,
                    $"{vesselId} must receive the player shuttle IFF");
                Assert.That((iff!.Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True,
                    $"{vesselId} must be marked as a player shuttle");
            }

            // Security consoles refuse non-security vessels without charging.
            var gridsBeforeDenied = Grids().Count();
            var balanceBeforeDenied = Balance();
            Purchase(console, "TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(balanceBeforeDenied),
                "Security console must not sell vessels outside the Security group");
            Assert.That(Grids().Count(), Is.EqualTo(gridsBeforeDenied),
                "Denied purchase must not spawn a shuttle");

            donors.SetSponsorLevelOverride(buyerId, null);
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SyndicateConsoleSellsForTelecrystals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var stationSystem = server.System<StationSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(0, 1), new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);

            console = entMan.SpawnEntity("ComputerShipyardSyndicate", new EntityCoordinates(grid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            var access = entMan.EnsureComponent<AccessComponent>(actor);
            access.Tags.Add("TypanCommand");
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var paid = -1;
            var gridsBefore = mapSystem.GetAllGrids(map.MapId).Count();
            var message = new ShipyardConsolePurchaseMessage("Infiltrator") { Actor = actor };
            yard.Order((console, entMan.GetComponent<ShipyardConsoleComponent>(console)), actor, buyer, message,
                () => true, (price, deliver) =>
                {
                    paid = price;
                    Assert.That(deliver(), Is.True, "Infiltrator purchase must deliver the shuttle");
                });

            Assert.That(paid, Is.EqualTo(85), "Taipan console must charge the telecrystal price");
            Assert.That(mapSystem.GetAllGrids(map.MapId).Count(), Is.EqualTo(gridsBefore + 1),
                "Syndicate purchase must spawn one shuttle grid");
            var shuttle = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            Assert.That(entMan.HasComponent<ShuttleComponent>(shuttle), Is.True);
            Assert.That(entMan.TryGetComponent<IFFComponent>(shuttle, out var iff), Is.True);
            Assert.That((iff!.Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True);
            Assert.That((iff.Flags & IFFFlags.HideLabel) != 0, Is.True, "Syndicate shuttle must hide its IFF label");
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SyndicateConsoleDebitsTelecrystalWallet()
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
        var mob = session.AttachedEntity!.Value;
        var db = server.ResolveDependency<IServerDbManager>();
        var user = session.UserId.UserId;
        await db.ChangePayrollBalance(user, true, 100);

        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var map = await pair.CreateTestMap();
        var mapId = map.MapId;
        var grids = 0;
        await server.WaitAssertion(() =>
        {
            var station = entities.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            entities.EnsureComponent<StationDataComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            server.System<SharedTransformSystem>().SetCoordinates(mob, coords);
            entities.EnsureComponent<AccessComponent>(mob).Tags.Add("TypanCommand");
            var console = entities.SpawnEntity("ComputerShipyardSyndicate", coords);
            Assert.That(server.System<PayrollSystem>().CanUseShipyard(mob, console, out var owner), Is.True);
            Assert.That(owner, Is.EqualTo(user));
            grids = maps.GetAllGrids(mapId).Count();
            var msg = new ShipyardConsolePurchaseMessage("Infiltrator") { Actor = mob };
            entities.EventBus.RaiseLocalEvent(console, msg);
        });

        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > grids, maxTicks: 600);
        var after = await db.ChangePayrollBalance(user, true, 0);
        Assert.That(after?.Telecrystals, Is.EqualTo(15), "Taipan shipyard must debit the telecrystal wallet");
        var credits = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(credits?.Credits, Is.EqualTo(4000), "Taipan shipyard must not touch the credit wallet");
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipyardSlotsAreGlobalAndRecallAfterDowngrade()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var donors = server.System<AntagTokenSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(0, 1), new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);

            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(grid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var userId = new NetUserId(buyer);
            var credits = 100_000;
            int Balance() => credits;

            void Pay(int price, Func<bool> deliver)
            {
                if (credits < price)
                    return;
                credits -= price;
                if (!deliver())
                    credits += price;
            }

            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);

            void Order(string vesselId, bool recall = false)
            {
                consoleComp.NextPurchaseTime = TimeSpan.Zero;
                var msg = new ShipyardConsolePurchaseMessage(vesselId, recall) { Actor = actor };
                yard.Order((console, consoleComp), actor, buyer, msg, () => true, Pay);
            }

            int ShuttleGridCount() => mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner);

            void DeleteShuttles()
            {
                var shuttles = mapSystem.GetAllGrids(map.MapId)
                    .Select(g => g.Owner)
                    .Where(g => g != map.Grid.Owner)
                    .ToList();
                foreach (var grid in shuttles)
                    entMan.DeleteEntity(grid);
            }

            var ownerDir = new ResPath($"/Shipyard/{buyer:N}");
            var pathA = new ResPath($"/Shipyard/{buyer:N}/TestShipyardVessel.yml");
            var pathB = new ResPath($"/Shipyard/{buyer:N}/TestShipyardVesselB.yml");
            var pathC = new ResPath($"/Shipyard/{buyer:N}/TestShipyardVesselC.yml");
            var pathD = new ResPath($"/Shipyard/{buyer:N}/TestShipyardVesselD.yml");

            // Base limit is one shuttle in total, stored in the legacy slot-0 path.
            Order("TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(99_000));
            Assert.That(ShuttleGridCount(), Is.EqualTo(1));
            Order("TestShipyardVessel");
            Order("TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(99_000), "A non-donor may own only one shuttle in total");
            Assert.That(ShuttleGridCount(), Is.EqualTo(1), "Denied purchases must not spawn shuttles");

            yard.SaveShips();
            Assert.That(resources.UserData.Exists(pathA), Is.True,
                "The single-slot save must stay at the original path");
            DeleteShuttles();
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            // A stored shuttle still occupies the only slot.
            Order("TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(99_000));
            Assert.That(ShuttleGridCount(), Is.Zero);

            // Sponsor level 2 raises the total limit to three shuttles of different models.
            donors.SetSponsorLevelOverride(userId, 2);
            Order("TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(98_000));
            Assert.That(ShuttleGridCount(), Is.EqualTo(1));
            Order("TestShipyardVesselC");
            Assert.That(Balance(), Is.EqualTo(97_000));
            Assert.That(ShuttleGridCount(), Is.EqualTo(2));
            Order("TestShipyardVesselD");
            Assert.That(Balance(), Is.EqualTo(97_000), "Must not buy past the global donor slot limit");
            Assert.That(ShuttleGridCount(), Is.EqualTo(2));
            Order("TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(97_000), "The same vessel model cannot be bought twice");

            yard.SaveShips();
            Assert.Multiple(() =>
            {
                Assert.That(resources.UserData.Exists(pathA), Is.True, "Slot 0 must remain untouched");
                Assert.That(resources.UserData.Exists(pathB), Is.True);
                Assert.That(resources.UserData.Exists(pathC), Is.True);
                Assert.That(resources.UserData.Exists(pathD), Is.False, "Denied purchase must not be stored");
            });
            DeleteShuttles();
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            // Losing donor status blocks new purchases but must not hide already owned ships.
            donors.SetSponsorLevelOverride(userId, 0);
            Order("TestShipyardVesselD");
            Assert.That(Balance(), Is.EqualTo(97_000));
            Assert.That(ShuttleGridCount(), Is.Zero);

            Order("TestShipyardVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(1));
            Order("TestShipyardVesselB", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(2));
            Order("TestShipyardVesselC", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(3));
            Order("TestShipyardVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(3), "An already deployed shuttle cannot be recalled twice");
            Assert.That(Balance(), Is.EqualTo(97_000), "Recalling owned ships must not charge credits");

            donors.SetSponsorLevelOverride(userId, null);
            DeleteShuttles();
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            foreach (var file in new[] { pathA, pathB, pathC, pathD })
            {
                if (resources.UserData.Exists(file))
                    resources.UserData.Delete(file);
            }
            if (resources.UserData.Exists(ownerDir))
                resources.UserData.Delete(ownerDir);
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExpeditionVesselCanOnlyBeRecalledAtExpeditionConsole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var stationSystem = server.System<StationSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid consolePublic = default;
        EntityUid consoleExpedition = default;
        EntityUid actor = default;
        EntityUid outpostGrid = default;
        MapId outpostMapId = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            mapSystem.CreateMap(out outpostMapId);
            var outpost = mapSystem.CreateGridEntity(outpostMapId);
            outpostGrid = outpost.Owner;
            mapSystem.SetTile(outpost.Owner, outpost.Comp, Vector2i.Zero, new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            stationSystem.AddGridToStation(station, outpostGrid);

            consolePublic = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            consoleExpedition = entMan.SpawnEntity("ComputerTabletopShipyardExpedition",
                new EntityCoordinates(outpostGrid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var credits = 5000;

            void Pay(int price, Func<bool> deliver)
            {
                if (credits < price)
                    return;
                credits -= price;
                if (!deliver())
                    credits += price;
            }

            void Order(EntityUid console, string vesselId, bool recall = false)
            {
                var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                comp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, comp), actor, buyer,
                    new ShipyardConsolePurchaseMessage(vesselId, recall) { Actor = actor }, () => true, Pay);
            }

            // Buy an expedition vessel through the lodge console; it is stored for the next round.
            Order(consoleExpedition, "TestShipyardExpeditionVessel");
            Assert.That(credits, Is.EqualTo(4000));
            var ship = mapSystem.GetAllGrids(outpostMapId).Select(g => g.Owner).Single(g => g != outpostGrid);
            yard.SaveShips();
            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            // Other shipyards list owned vessels but cannot recall an expedition shuttle without a suitable dock.
            Order(consolePublic, "TestShipyardExpeditionVessel", recall: true);
            Assert.That(credits, Is.EqualTo(4000), "Recall must not charge credits");
            Assert.That(mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner), Is.Zero,
                "An expedition vessel must not be recalled at a non-expedition console");

            // The expedition lodge console is the only place that can recall it.
            Order(consoleExpedition, "TestShipyardExpeditionVessel", recall: true);
            Assert.That(credits, Is.EqualTo(4000), "Recall must not charge credits");
            var restored = mapSystem.GetAllGrids(outpostMapId).Select(g => g.Owner).Single(g => g != outpostGrid);
            Assert.That(entMan.HasComponent<IFFComponent>(restored), Is.True);
            Assert.That(stationSystem.GetOwningStation(restored), Is.EqualTo(station),
                "An owned expedition vessel remains part of the station when recalled at the lodge console");

            var ownerDir = new ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(ownerDir))
                resources.UserData.Delete(ownerDir);
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(outpostMapId);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipyardConsoleRepairsUpgradesAndSellsOwnedShuttle()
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
        var mob = session.AttachedEntity!.Value;
        var db = server.ResolveDependency<IServerDbManager>();
        var user = session.UserId.UserId;
        await db.ChangePayrollBalance(user, false, 100_000);

        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var map = await pair.CreateTestMap();
        var mapId = map.MapId;
        EntityUid console = default;
        await server.WaitAssertion(() =>
        {
            var station = entities.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            entities.EnsureComponent<StationDataComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            server.System<SharedTransformSystem>().SetCoordinates(mob, coords);
            console = entities.SpawnEntity("ComputerShipyardPublic", coords);
            Assert.That(server.System<PayrollSystem>().CanUseShipyard(mob, console, out var owner), Is.True);
            Assert.That(owner, Is.EqualTo(user));
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsolePurchaseMessage("TestShipyardVessel") { Actor = mob });
        });

        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > 1, maxTicks: 600);

        var ship = EntityUid.Invalid;
        EntityUid wall = default;
        await server.WaitAssertion(() =>
        {
            ship = maps.GetAllGrids(mapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            var shipGrid = entities.GetComponent<MapGridComponent>(ship);
            var change = maps.GetAllTiles(ship, shipGrid).First().GridIndices;
            var center = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);
            wall = entities.SpawnEntity("WallShuttle", center);
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 10), true);
        });

        var afterBuy = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;

        // Repair the deployed shuttle: 50 + 5 * 10 damage = 100 credits.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleRepairMessage("TestShipyardVessel", 0, 100) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.GetComponent<DamageableComponent>(wall).TotalDamage <= 0, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterBuy - 100));

        // Install the basic deflector shield on the deployed small shuttle.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("TestShipyardVessel", 0, ShipyardUpgrade.Shield, 1, 50_000)
                    { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.TryGetComponent<SectorDeflectorComponent>(ship, out var shield) && shield.ShuttleTier == 1,
            maxTicks: 600);
        var afterUpgrade = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        Assert.That(afterUpgrade, Is.EqualTo(afterBuy - 100 - 50_000));

        // Sell the deployed shuttle: (1000 + 50000 upgrades) * 80% = 40800 credits; the grid must disappear.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleSellMessage("TestShipyardVessel", 0, 40_800) { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() == 1, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits,
            Is.EqualTo(afterUpgrade + 40_800));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(ship), Is.True, "A sold deployed shuttle must be removed from the map");
        });

        await pair.CleanReturnAsync();
    }
}
