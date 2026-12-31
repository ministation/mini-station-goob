// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server._Mini.AntagTokens;
using Content.Server._Mini.Payroll;
using Content.Server._Mini.ShipyardShop;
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
using Content.Shared.Access.Systems;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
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

- type: vessel
  id: TestShipyardSecurityVesselB
  parent: BaseVessel
  name: Test Security Vessel B
  description: A second security vessel used by shipyard slot tests.
  price: 1000
  category: Small
  group: Security
  shuttlePath: /Maps/Shuttles/emergency_relic.yml

- type: vessel
  id: TestShipyardSyndicateVessel
  parent: BaseVessel
  name: Test Syndicate Vessel
  description: A syndicate vessel used by shipyard slot tests.
  price: 1000
  category: Small
  group: Syndicate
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

            Assert.That(basic.TryGetComponent<AccessReaderComponent>(out var basicReader, compFact), Is.True);
            Assert.That(basicReader!.AccessLists.SelectMany(x => x).Select(x => x.Id), Does.Contain("Shipyard"),
                "Station shipyard console must accept the Shipyard access level");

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
                    !v.Abstract && v.Group == VesselGroup.Security &&
                    v.ID is not ("TestShipyardSecurityVessel" or "TestShipyardSecurityVesselB")),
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
                    !v.Abstract && v.Group == VesselGroup.Syndicate && v.ID != "TestShipyardSyndicateVessel"),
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
                // A fresh owner per purchase keeps each shuttle inside the single base faction slot.
                yard.Order((targetConsole, comp), actor, Guid.NewGuid(), msg, () => true, Pay);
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
    public async Task SyndicateShipyardShuttlesHaveNoFullStealth()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var stationSystem = server.System<StationSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var shuttles = entMan.System<Content.Shared.Shuttles.Systems.SharedShuttleSystem>();
        var resources = server.ResolveDependency<Robust.Shared.ContentPack.IResourceManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, map.Grid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardSyndicate", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Add("TypanCommand");
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var loader = server.System<Robust.Shared.EntitySerialization.Systems.MapLoaderSystem>();

            // No shuttle keeps full IFF stealth: map flags and IFF consoles must not hide the grid.
            mapSystem.CreateMap(out var yaoMapId);
            try
            {
                Assert.That(loader.TryLoadGrid(yaoMapId, new ResPath("/Maps/Shuttles/infiltrator.yml"), out var yaoGrid), Is.True);
                var yaoShip = yaoGrid!.Value.Owner;
                Assert.That(entMan.TryGetComponent<IFFComponent>(yaoShip, out var yaoIff), Is.True);
                Assert.That((yaoIff!.Flags & IFFFlags.Hide) != 0, Is.False, "NukeOps shuttle must not start hidden");
                Assert.That(shuttles.CanDraw(yaoShip, entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(yaoShip), yaoIff), Is.True);
                var consoleQuery = entMan.AllEntityQueryEnumerator<IFFConsoleComponent, TransformComponent>();
                while (consoleQuery.MoveNext(out _, out var consoleComp, out var consoleXform))
                {
                    if (consoleXform.GridUid != yaoShip)
                        continue;
                    Assert.That((consoleComp.AllowedFlags & IFFFlags.Hide) == 0,
                        "shuttle IFF console must not allow full stealth");
                }
            }
            finally
            {
                mapSystem.DeleteMap(yaoMapId);
            }

            string[] vessels = { "Infiltrator", "Hunter", "Swordfish", "Voltage" };
            var buyers = new Dictionary<string, Guid>();
            var paths = new List<ResPath>();
            var ownerDirs = new List<ResPath>();
            foreach (var vid in vessels)
            {
                var buyer = Guid.NewGuid();
                buyers[vid] = buyer;
                var ownerDir = new ResPath($"/Shipyard/{buyer:N}");
                ownerDirs.Add(ownerDir);
                var path = new ResPath($"/Shipyard/{buyer:N}/{vid}.yml");
                paths.Add(path);

                entMan.GetComponent<ShipyardConsoleComponent>(console).NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, entMan.GetComponent<ShipyardConsoleComponent>(console)), actor, buyer,
                    new ShipyardConsolePurchaseMessage(vid) { Actor = actor }, () => true, (_, deliver) => deliver());
            }

            var deployedShips = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => g != map.Grid.Owner).ToList();
            Assert.That(deployedShips, Has.Count.EqualTo(vessels.Length), "All four syndicate shuttles must deploy");
            foreach (var ship in deployedShips)
            {
                entMan.TryGetComponent<IFFComponent>(ship, out var iff);
                Assert.That(iff, Is.Not.Null);
                Assert.That((iff!.Flags & IFFFlags.Hide) != 0, Is.False, $"Fresh purchase {ship} must not have IFF Hide");
                Assert.That(shuttles.CanDraw(ship, entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(ship), iff), Is.True);
                // Simulate ships saved with full stealth enabled before returning to the hangar.
                shuttles.AddIFFFlag(ship, IFFFlags.Hide, iff);
            }

            yard.SaveShips();
            foreach (var ship in deployedShips)
                entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            foreach (var vid in vessels)
            {
                entMan.GetComponent<ShipyardConsoleComponent>(console).NextPurchaseTime = TimeSpan.Zero;
                var msg = new ShipyardConsolePurchaseMessage(vid, recall: true, slot: 0) { Actor = actor };
                yard.Order((console, entMan.GetComponent<ShipyardConsoleComponent>(console)), actor, buyers[vid], msg,
                    () => true, (_, deliver) => deliver());
            }

            var recalledShips = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => g != map.Grid.Owner).ToList();
            Assert.That(recalledShips, Has.Count.EqualTo(vessels.Length), "All four syndicate shuttles must recall");
            foreach (var ship in recalledShips)
            {
                entMan.TryGetComponent<IFFComponent>(ship, out var iff);
                Assert.That(iff, Is.Not.Null);
                Assert.That((iff!.Flags & IFFFlags.Hide) != 0, Is.False, $"Recalled purchase {ship} must not have IFF Hide");
                Assert.That(shuttles.CanDraw(ship, entMan.GetComponent<Robust.Shared.Physics.Components.PhysicsComponent>(ship), iff), Is.True);
                entMan.DeleteEntity(ship);
            }

            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            foreach (var file in paths)
                if (resources.UserData.Exists(file))
                    resources.UserData.Delete(file);
            foreach (var dir in ownerDirs)
                if (resources.UserData.Exists(dir))
                    resources.UserData.Delete(dir);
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
    public async Task ShipyardSlotsAreSeparateByFactionAndRecallAfterDowngrade()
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
        EntityUid consolePublic = default;
        EntityUid consoleSecurity = default;
        EntityUid consoleSyndicate = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(0, 1), new Tile(tileDef.TileId));

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);

            consolePublic = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(grid, 0.5f, 0.5f));
            consoleSecurity = entMan.SpawnEntity("ComputerShipyardSecurity", new EntityCoordinates(grid, 0.5f, 0.5f));
            consoleSyndicate = entMan.SpawnEntity("ComputerShipyardSyndicate", new EntityCoordinates(grid, 0.5f, 0.5f));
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

            var publicComp = entMan.GetComponent<ShipyardConsoleComponent>(consolePublic);
            var securityComp = entMan.GetComponent<ShipyardConsoleComponent>(consoleSecurity);
            var syndicateComp = entMan.GetComponent<ShipyardConsoleComponent>(consoleSyndicate);

            void Order(EntityUid console, string vesselId, bool recall = false)
            {
                var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                comp.NextPurchaseTime = TimeSpan.Zero;
                var msg = new ShipyardConsolePurchaseMessage(vesselId, recall) { Actor = actor };
                yard.Order((console, comp), actor, buyer, msg, () => true, Pay);
            }

            int ShuttleGridCount() => mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner);
            List<string> OwnedIds(EntityUid console)
            {
                var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                return yard.BuildState(comp, buyer, credits, true, comp.Telecrystals)
                    .Owned.Select(o => o.Vessel.ToString()).ToList();
            }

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
            var pathSecurityA = new ResPath($"/Shipyard/{buyer:N}/TestShipyardSecurityVessel.yml");
            var pathSecurityB = new ResPath($"/Shipyard/{buyer:N}/TestShipyardSecurityVesselB.yml");
            var pathSyndicate = new ResPath($"/Shipyard/{buyer:N}/TestShipyardSyndicateVessel.yml");
            var access = entMan.GetComponent<AccessComponent>(actor);

            // Base limit is one slot per faction; the legacy slot-0 path is kept.
            Order(consolePublic, "TestShipyardVessel");
            Assert.That(Balance(), Is.EqualTo(99_000));
            Assert.That(ShuttleGridCount(), Is.EqualTo(1));
            Order(consolePublic, "TestShipyardVessel");
            Order(consolePublic, "TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(99_000), "A non-donor may own only one civilian shuttle");
            Assert.That(ShuttleGridCount(), Is.EqualTo(1), "Denied purchases must not spawn shuttles");

            // Security and Syndicate slots are independent from the civilian one.
            access.Tags.Add("Security");
            Order(consoleSecurity, "TestShipyardSecurityVessel");
            Assert.That(Balance(), Is.EqualTo(98_000), "A security shuttle must use its own faction slot");
            Order(consoleSecurity, "TestShipyardSecurityVessel");
            Order(consoleSecurity, "TestShipyardSecurityVesselB");
            Assert.That(Balance(), Is.EqualTo(98_000), "A non-donor may own only one security shuttle");

            access.Tags.Add("TypanCommand");
            Order(consoleSyndicate, "TestShipyardSyndicateVessel");
            Assert.That(Balance(), Is.EqualTo(97_999), "A syndicate shuttle must use its own faction slot");
            Order(consoleSyndicate, "TestShipyardSyndicateVessel");
            Assert.That(Balance(), Is.EqualTo(97_999));

            // Every console sees and counts only its own faction in the Dock tab.
            Assert.Multiple(() =>
            {
                var publicState = yard.BuildState(publicComp, buyer, credits, true, false);
                Assert.That(publicState.SlotsUsed, Is.EqualTo(1));
                Assert.That(publicState.SlotLimit, Is.EqualTo(1));
                Assert.That(OwnedIds(consolePublic), Is.EquivalentTo(new[] { "TestShipyardVessel" }));

                var securityState = yard.BuildState(securityComp, buyer, credits, true, false);
                Assert.That(securityState.SlotsUsed, Is.EqualTo(1));
                Assert.That(securityState.SlotLimit, Is.EqualTo(1));
                Assert.That(OwnedIds(consoleSecurity), Is.EquivalentTo(new[] { "TestShipyardSecurityVessel" }));

                var syndicateState = yard.BuildState(syndicateComp, buyer, credits, true, true);
                Assert.That(syndicateState.SlotsUsed, Is.EqualTo(1));
                Assert.That(syndicateState.SlotLimit, Is.EqualTo(1));
                Assert.That(OwnedIds(consoleSyndicate), Is.EquivalentTo(new[] { "TestShipyardSyndicateVessel" }));
            });

            // Any donation unlocks a second slot per faction; Golden (3) still grants only two.
            donors.SetSponsorLevelOverride(userId, 2);
            Assert.Multiple(() =>
            {
                Assert.That(yard.BuildState(publicComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(2));
                Assert.That(yard.BuildState(securityComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(2));
                Assert.That(yard.BuildState(syndicateComp, buyer, 0, true, true).SlotLimit, Is.EqualTo(2));
            });
            donors.SetSponsorLevelOverride(userId, 3);
            Assert.Multiple(() =>
            {
                Assert.That(yard.BuildState(publicComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(2),
                    "Golden tier must not grant a third slot");
                Assert.That(yard.BuildState(securityComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(2),
                    "Golden tier must not grant a third slot");
            });
            Order(consolePublic, "TestShipyardVesselB");
            Assert.That(Balance(), Is.EqualTo(96_999));
            Order(consoleSecurity, "TestShipyardSecurityVesselB");
            Assert.That(Balance(), Is.EqualTo(95_999));
            Order(consolePublic, "TestShipyardVesselC");
            Assert.That(Balance(), Is.EqualTo(95_999), "Must not buy past the two civilian slots");
            Assert.That(ShuttleGridCount(), Is.EqualTo(5));

            // Giga Unati (5) unlocks the third slot in every faction; higher levels stay capped at three.
            donors.SetSponsorLevelOverride(userId, 5);
            Assert.Multiple(() =>
            {
                Assert.That(yard.BuildState(publicComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(3));
                Assert.That(yard.BuildState(securityComp, buyer, 0, true, false).SlotLimit, Is.EqualTo(3));
                Assert.That(yard.BuildState(syndicateComp, buyer, 0, true, true).SlotLimit, Is.EqualTo(3));
            });
            Order(consolePublic, "TestShipyardVesselC");
            Assert.That(Balance(), Is.EqualTo(94_999));
            donors.SetSponsorLevelOverride(userId, 20);
            Order(consolePublic, "TestShipyardVesselD");
            Assert.That(Balance(), Is.EqualTo(94_999), "Slot count must cap at three");
            Assert.Multiple(() =>
            {
                var publicState = yard.BuildState(publicComp, buyer, credits, true, false);
                Assert.That(publicState.SlotsUsed, Is.EqualTo(3));
                Assert.That(publicState.SlotLimit, Is.EqualTo(3));
                Assert.That(OwnedIds(consolePublic),
                    Is.EquivalentTo(new[] { "TestShipyardVessel", "TestShipyardVesselB", "TestShipyardVesselC" }));
                var securityState = yard.BuildState(securityComp, buyer, credits, true, false);
                Assert.That(securityState.SlotsUsed, Is.EqualTo(2));
                Assert.That(OwnedIds(consoleSecurity),
                    Is.EquivalentTo(new[] { "TestShipyardSecurityVessel", "TestShipyardSecurityVesselB" }));
            });

            yard.SaveShips();
            Assert.Multiple(() =>
            {
                Assert.That(resources.UserData.Exists(pathA), Is.True, "Slot 0 must remain untouched");
                Assert.That(resources.UserData.Exists(pathB), Is.True);
                Assert.That(resources.UserData.Exists(pathC), Is.True);
                Assert.That(resources.UserData.Exists(pathD), Is.False, "Denied purchase must not be stored");
                Assert.That(resources.UserData.Exists(pathSecurityA), Is.True);
                Assert.That(resources.UserData.Exists(pathSecurityB), Is.True);
                Assert.That(resources.UserData.Exists(pathSyndicate), Is.True);
            });
            DeleteShuttles();
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            // Losing donor status blocks new purchases but must not hide already owned ships.
            donors.SetSponsorLevelOverride(userId, 0);
            Assert.Multiple(() =>
            {
                var publicState = yard.BuildState(publicComp, buyer, credits, true, false);
                Assert.That(publicState.SlotsUsed, Is.EqualTo(3));
                Assert.That(publicState.SlotLimit, Is.EqualTo(1));
                Assert.That(publicState.Owned, Has.Count.EqualTo(3));
            });
            Order(consolePublic, "TestShipyardVesselD");
            Assert.That(Balance(), Is.EqualTo(94_999));
            Assert.That(ShuttleGridCount(), Is.Zero);

            // A civilian console cannot recall Security or Syndicate shuttles.
            Order(consolePublic, "TestShipyardSecurityVessel", recall: true);
            Order(consolePublic, "TestShipyardSyndicateVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.Zero, "Civilian console must not return foreign faction shuttles");

            Order(consolePublic, "TestShipyardVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(1));
            Order(consolePublic, "TestShipyardVesselB", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(2));
            Order(consolePublic, "TestShipyardVesselC", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(3));
            Order(consolePublic, "TestShipyardVessel", recall: true);
            Assert.Multiple(() =>
            {
                var returnedState = yard.BuildState(publicComp, buyer, credits, true, false);
                Assert.That(returnedState.Owned.Single(o => o.Vessel.ToString() == "TestShipyardVessel").Deployed,
                    Is.False, "Returning a deployed shuttle must move it back to the hangar");
                Assert.That(Balance(), Is.EqualTo(94_999), "Returning a deployed shuttle must not charge credits");
            });
            Order(consoleSecurity, "TestShipyardSecurityVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(4));
            Order(consoleSecurity, "TestShipyardSecurityVesselB", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(5));
            Order(consoleSyndicate, "TestShipyardSyndicateVessel", recall: true);
            Assert.That(ShuttleGridCount(), Is.EqualTo(6));
            Assert.That(Balance(), Is.EqualTo(94_999), "Recalling owned ships must not charge credits");

            donors.SetSponsorLevelOverride(userId, null);
            DeleteShuttles();
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            foreach (var file in new[]
                     {
                         pathA, pathB, pathC, pathD, pathSecurityA, pathSecurityB, pathSyndicate,
                     })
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
        MapId otherMapId = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            mapSystem.CreateMap(out outpostMapId);
            mapSystem.CreateMap(out otherMapId);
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

        var yard = server.System<ShipyardSystem>();
        var transform = server.System<SharedTransformSystem>();
        var buyer = Guid.NewGuid();
        var credits = 5000;
        const string vesselId = "TestShipyardExpeditionVessel";
        var ownerDir = new ResPath($"/Shipyard/{buyer:N}");
        var path = new ResPath($"/Shipyard/{buyer:N}/{vesselId}.yml");
        EntityUid ship = default;
        EntityUid restored = default;

        void Pay(int price, Func<bool> deliver)
        {
            if (credits < price)
                return;
            credits -= price;
            if (!deliver())
                credits += price;
        }

        void Order(EntityUid console, bool recall = false, int slot = -1)
        {
            var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            comp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((console, comp), actor, buyer,
                new ShipyardConsolePurchaseMessage(vesselId, recall, slot) { Actor = actor }, () => true, Pay);
        }

        await server.WaitAssertion(() =>
        {
            // Buy an expedition vessel through the lodge console; the civilian dock lists it everywhere.
            Order(consoleExpedition);
            Assert.That(credits, Is.EqualTo(4000));
            ship = mapSystem.GetAllGrids(outpostMapId).Select(g => g.Owner).Single(g => g != outpostGrid);

            var publicComp = entMan.GetComponent<ShipyardConsoleComponent>(consolePublic);
            var expeditionComp = entMan.GetComponent<ShipyardConsoleComponent>(consoleExpedition);
            var publicState = yard.BuildState(publicComp, buyer, credits, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(publicState.Owned, Has.Count.EqualTo(1),
                    "Civilian consoles must still list an owned expedition shuttle in the Dock tab");
                Assert.That(publicState.Owned[0].Deployed, Is.True);
                Assert.That(publicState.SlotsUsed, Is.EqualTo(1), "Expedition shuttles use the civilian slot pool");
            });
            var expeditionState = yard.BuildState(expeditionComp, buyer, credits, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(expeditionState.Owned, Has.Count.EqualTo(1));
                Assert.That(expeditionState.SlotsUsed, Is.EqualTo(1));
            });

            transform.SetMapCoordinates(ship, new MapCoordinates(new Vector2(100, 100), otherMapId));
            Assert.That(mapSystem.GetAllGrids(otherMapId).Count(), Is.EqualTo(1));

            // A deployed expedition shuttle can be returned to the hangar from a civilian console.
            Order(consolePublic, recall: true, slot: 0);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(4000), "Return must not charge credits");
                Assert.That(resources.UserData.Exists(path), Is.True,
                    "Returning must save the expedition shuttle snapshot");
                var publicStateAfter = yard.BuildState(publicComp, buyer, credits, true, false);
                Assert.That(publicStateAfter.Owned, Has.Count.EqualTo(1));
                Assert.That(publicStateAfter.Owned[0].Deployed, Is.False,
                    "A civilian console must return a deployed expedition shuttle to the hangar");
            });
        });

        await PoolManager.WaitUntil(server,
            () => mapSystem.GetAllGrids(otherMapId).Count() == 0 &&
                  mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner) == 0 &&
                  mapSystem.GetAllGrids(outpostMapId).Count() == 1, maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            var publicComp = entMan.GetComponent<ShipyardConsoleComponent>(consolePublic);
            var expeditionComp = entMan.GetComponent<ShipyardConsoleComponent>(consoleExpedition);
            Assert.That(entMan.Deleted(ship), Is.True, "Returned expedition shuttle grid must be removed from the map");

            // Stored expedition shuttles are still visible in civilian docks but only returned from the lodge.
            var storedPublicState = yard.BuildState(publicComp, buyer, credits, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(storedPublicState.Owned, Has.Count.EqualTo(1));
                Assert.That(storedPublicState.Owned[0].Deployed, Is.False);
            });
            Order(consolePublic, recall: true, slot: 0);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(4000), "Recall must not charge credits");
                Assert.That(mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner), Is.Zero,
                    "An expedition vessel must not be recalled from storage at a non-expedition console");
                Assert.That(mapSystem.GetAllGrids(outpostMapId).Count(), Is.EqualTo(1),
                    "A denied stored recall must not spawn a shuttle at the outpost");
            });

            // The expedition lodge console is the only place that can recall it.
            Order(consoleExpedition, recall: true, slot: 0);
            Assert.That(credits, Is.EqualTo(4000), "Recall must not charge credits");
            restored = mapSystem.GetAllGrids(outpostMapId).Select(g => g.Owner).Single(g => g != outpostGrid);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<IFFComponent>(restored), Is.True);
                Assert.That(stationSystem.GetOwningStation(restored), Is.EqualTo(station),
                    "An owned expedition vessel remains part of the station when recalled at the lodge console");
            });

            // The lodge console also returns the deployed shuttle to the hangar.
            transform.SetMapCoordinates(restored, new MapCoordinates(new Vector2(100, 100), otherMapId));
            Order(consoleExpedition, recall: true, slot: 0);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(4000), "Return must not charge credits");
                Assert.That(resources.UserData.Exists(path), Is.True);
                var expeditionStateAfter = yard.BuildState(expeditionComp, buyer, credits, true, false);
                Assert.That(expeditionStateAfter.Owned, Has.Count.EqualTo(1));
                Assert.That(expeditionStateAfter.Owned[0].Deployed, Is.False,
                    "The lodge console must return the deployed shuttle to the hangar");
            });
        });

        await PoolManager.WaitUntil(server,
            () => mapSystem.GetAllGrids(otherMapId).Count() == 0 &&
                  mapSystem.GetAllGrids(outpostMapId).Count() == 1, maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(restored), Is.True, "Returned expedition shuttle grid must be removed");
        });

        await server.WaitPost(() =>
        {
            if (resources.UserData.Exists(ownerDir))
                resources.UserData.Delete(ownerDir);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(outpostMapId);
            mapSystem.DeleteMap(otherMapId);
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
        EntityUid crew = default;
        Vector2 crewStartPos = default;
        double crewStartRot = 0;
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

        // Repair the deployed shuttle: 25 + 2 * 10 damage = 45 credits.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleRepairMessage("TestShipyardVessel", 0, 45) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.GetComponent<DamageableComponent>(wall).TotalDamage <= 0, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterBuy - 45));

        await server.WaitAssertion(() =>
        {
            var damageable = entities.GetComponent<DamageableComponent>(wall);
            Assert.That(damageable.Damage.DamageDict.ContainsKey("Blunt"), Is.True,
                "Repair must preserve the wall's supported damage types");
        });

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
        Assert.That(afterUpgrade, Is.EqualTo(afterBuy - 45 - 50_000));

        await server.WaitAssertion(() =>
        {
            EntityUid seat = default;
            var straps = entities.EntityQueryEnumerator<StrapComponent, TransformComponent>();
            while (straps.MoveNext(out var seatUid, out _, out var seatXform))
            {
                if (seatXform.GridUid == ship && seatXform.Anchored)
                {
                    seat = seatUid;
                    break;
                }
            }
            Assert.That(seat, Is.Not.EqualTo(EntityUid.Invalid), "Test shuttle must have a seat");
            crew = entities.SpawnEntity("MobHuman", new EntityCoordinates(seat, Vector2.Zero));
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(crew, crew, seat, popup: false), Is.True,
                "Crew must start buckled to the seat");
        });
        await server.WaitIdleAsync();

        // Sell the deployed shuttle: (1000 + 50000 upgrades) * 80% = 40800 credits; the grid must disappear.
        await server.WaitAssertion(() =>
        {
            var xformSystem = server.System<SharedTransformSystem>();
            crewStartPos = xformSystem.GetWorldPosition(crew);
            crewStartRot = xformSystem.GetWorldRotation(crew).Theta;

            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleSellMessage("TestShipyardVessel", 0, 40_800) { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() == 1, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits,
            Is.EqualTo(afterUpgrade + 40_800));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.Deleted(ship), Is.True, "A sold deployed shuttle must be removed from the map");
            Assert.That(entities.Deleted(crew), Is.False, "Crew must survive the sale of their shuttle");
            var crewXform = entities.GetComponent<TransformComponent>(crew);
            var xformSystem = server.System<SharedTransformSystem>();
            var crewNow = xformSystem.GetMapCoordinates(crew, crewXform);
            var crewNowRot = xformSystem.GetWorldRotation(crewXform).Theta;
            Assert.Multiple(() =>
            {
                Assert.That(crewXform.GridUid, Is.Not.EqualTo(ship),
                    "Crew must not stay attached to the sold shuttle grid");
                Assert.That(crewXform.MapID, Is.EqualTo(mapId));
                Assert.That((crewNow.Position - crewStartPos).Length(), Is.LessThan(0.01f),
                    "Crew must stay at their previous world position");
                Assert.That(Math.Abs(Math.IEEERemainder(crewNowRot - crewStartRot, 2 * Math.PI)), Is.LessThan(0.01f),
                    "Crew must keep their previous world rotation");
                Assert.That(entities.GetComponent<MobStateComponent>(crew).CurrentState, Is.Not.EqualTo(MobState.Dead),
                    "Crew must not die when the shuttle is sold");
                Assert.That(entities.GetComponent<BuckleComponent>(crew).Buckled, Is.False,
                    "Crew must be unbuckled before the shuttle is removed");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PassengerAndGuildMasterCanUseStationShipyardConsole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var sharedAccess = server.System<SharedAccessSystem>();
        var reader = server.System<AccessReaderSystem>();

        EntityUid console = default;
        EntityUid passenger = default;
        EntityUid guildMaster = default;
        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var coords = new EntityCoordinates(grid, 0.5f, 0.5f);
            console = entMan.SpawnEntity("ComputerShipyard", coords);
            passenger = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<AccessComponent>(passenger);
            guildMaster = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<AccessComponent>(guildMaster);
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var jobs = server.ProtoMan;
            sharedAccess.SetAccessToJob(passenger, jobs.Index<JobPrototype>("Passenger"), extended: false);
            sharedAccess.SetAccessToJob(guildMaster, jobs.Index<JobPrototype>("AdventurerGuildMaster"), extended: false);

            Assert.That(reader.IsAllowed(passenger, console), Is.True,
                "Passenger must be allowed to open the station shipyard console");
            Assert.That(reader.IsAllowed(guildMaster, console), Is.True,
                "Guild master must retain access to the station shipyard console");
            var passengerAccess = entMan.GetComponent<AccessComponent>(passenger);
            Assert.Multiple(() =>
            {
                Assert.That(passengerAccess.Tags, Does.Contain("Shipyard"));
                Assert.That(passengerAccess.Tags, Does.Not.Contain("Cargo"),
                    "Passenger must not gain general Cargo access");
                Assert.That(passengerAccess.Tags, Does.Not.Contain("Command"));
            });
            Assert.That(entMan.GetComponent<AccessComponent>(guildMaster).Tags, Does.Contain("Shipyard"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedShuttleReturnsToDock()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var resources = server.ResolveDependency<IResourceManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        MapId otherMapId = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(grid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
            mapSystem.CreateMap(out otherMapId);
        });
        await server.WaitIdleAsync();

        var buyer = Guid.NewGuid();
        var credits = 5000;
        var path = new ResPath($"/Shipyard/{buyer:N}/TestShipyardVessel.yml");
        EntityUid ship = default;
        EntityUid crew = default;
        Vector2 crewPos = default;
        double crewRot = 0;

        void Pay(int price, Func<bool> deliver)
        {
            if (credits < price)
                return;
            credits -= price;
            if (!deliver())
                credits += price;
        }

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            void Order(string vesselId, bool recall = false, int slot = -1)
            {
                consoleComp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, consoleComp), actor, buyer,
                    new ShipyardConsolePurchaseMessage(vesselId, recall, slot) { Actor = actor }, () => true, Pay);
            }

            Order("TestShipyardVessel");
            Assert.That(credits, Is.EqualTo(4000));
            ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);

            // The purchased shuttle is docked to the station. Returning it right away is the
            // regression: a docked shuttle must still be stored and removed from the map.
            var metadata = server.System<MetaDataSystem>();
            var cargo = entMan.SpawnEntity("FoodApple", new EntityCoordinates(ship, 0.5f, 0.5f));
            metadata.SetEntityName(cargo, "return-cargo");
            // Pick an empty interior tile; (0.5, 0.5) of the relic is occupied by a wall-mounted generator.
            crew = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ship, 7.5f, -1.5f));
            metadata.SetEntityName(crew, "return-crew");
            var crewStartXform = entMan.GetComponent<TransformComponent>(crew);
            var crewStart = server.System<SharedTransformSystem>();
            crewPos = crewStart.GetWorldPosition(crewStartXform);
            crewRot = crewStart.GetWorldRotation(crewStartXform).Theta;

            Order("TestShipyardVessel", recall: true, slot: 0);
            var immediatePos = crewStart.GetWorldPosition(crewStartXform);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(4000), "Returning a deployed shuttle must not charge credits");
                Assert.That((immediatePos - crewPos).Length(), Is.LessThan(0.01f),
                    $"Crew must not move during evacuation (start {crewPos}, immediate {immediatePos})");
                Assert.That(resources.UserData.Exists(path), Is.True,
                    "Returning must save the shuttle snapshot immediately");
            });

            var state = yard.BuildState(consoleComp, buyer, credits, true, false);
            Assert.That(state.Owned, Has.Count.EqualTo(1));
            Assert.Multiple(() =>
            {
                Assert.That(state.Owned[0].Deployed, Is.False, "Returned shuttle must be back in the hangar");
                Assert.That(state.Owned[0].Slot, Is.EqualTo(0));
            });
        });

        await PoolManager.WaitUntil(server,
            () => mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner) == 0, maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            var transform = server.System<SharedTransformSystem>();
            var crewXform = entMan.GetComponent<TransformComponent>(crew);
            var crewNow = transform.GetMapCoordinates(crew, crewXform);
            var crewNowRot = transform.GetWorldRotation(crewXform).Theta;
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(ship), Is.True, "Returned shuttle grid must be removed from the map");
                Assert.That(entMan.Deleted(crew), Is.False, "Crew must be evacuated instead of deleted");
                Assert.That(crewXform.GridUid, Is.Not.EqualTo(ship),
                    "Crew must not stay attached to the removed shuttle grid");
                Assert.That(crewXform.MapID, Is.EqualTo(map.MapId));
                Assert.That((crewNow.Position - crewPos).Length(), Is.LessThan(0.01f),
                    $"Crew must stay at their previous world position (start {crewPos}, now {crewNow.Position})");
                Assert.That(Math.Abs(Math.IEEERemainder(crewNowRot - crewRot, 2 * Math.PI)), Is.LessThan(0.01f),
                    "Crew must keep their previous world rotation");
                Assert.That(resources.UserData.TryReadAllText(path, out var saved), Is.True);
                Assert.That(saved, Does.Not.Contain("return-cargo"), "Loose cargo must not persist between rounds");
                Assert.That(saved, Does.Not.Contain("return-crew"), "Snapshot must exclude evacuated crew");
            });

            // A stored shuttle can be recalled from the hangar again and docks at the station.
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((console, consoleComp), actor, buyer,
                new ShipyardConsolePurchaseMessage("TestShipyardVessel", true, 0) { Actor = actor }, () => true, Pay);
            var recalled = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(4000), "Recalling a stored shuttle must not charge credits");
                Assert.That(entMan.GetComponent<TransformComponent>(recalled).MapID, Is.EqualTo(map.MapId));
                Assert.That(entMan.HasComponent<ShuttleComponent>(recalled), Is.True);
            });

            // Returning a shuttle in space on another map also stores it.
            transform.SetMapCoordinates(recalled, new MapCoordinates(new Vector2(100, 100), otherMapId));
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((console, consoleComp), actor, buyer,
                new ShipyardConsolePurchaseMessage("TestShipyardVessel", true, 0) { Actor = actor }, () => true, Pay);
            Assert.That(credits, Is.EqualTo(4000), "Returning from another map must not charge credits");
        });

        await PoolManager.WaitUntil(server,
            () => mapSystem.GetAllGrids(otherMapId).Count() == 0 &&
                  mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner) == 0, maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            var state = yard.BuildState(consoleComp, buyer, credits, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(mapSystem.GetAllGrids(otherMapId).Count(), Is.Zero,
                    "Returning a shuttle from another map must remove its grid");
                Assert.That(state.Owned, Has.Count.EqualTo(1));
                Assert.That(state.Owned[0].Deployed, Is.False);
            });
        });

        await server.WaitPost(() =>
        {
            var ownerDir = new ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(path))
                resources.UserData.Delete(path);
            if (resources.UserData.Exists(ownerDir))
                resources.UserData.Delete(ownerDir);
            server.System<ShipyardSystem>().OnRoundRestart(new RoundRestartCleanupEvent());
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(otherMapId);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedShuttleReturnUsesSelectedSlot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var transform = server.System<SharedTransformSystem>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        MapId otherMapId = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, grid);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(grid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
            mapSystem.CreateMap(out otherMapId);
        });
        await server.WaitIdleAsync();

        var buyer = Guid.NewGuid();
        var donor = Guid.NewGuid();
        const string vesselId = "TestShipyardVessel";
        var donorPath = new ResPath($"/Shipyard/{donor:N}/{vesselId}.yml");
        var buyerDir = new ResPath($"/Shipyard/{buyer:N}");
        var storedPath = new ResPath($"/Shipyard/{buyer:N}/{vesselId}.1.yml");
        var returnedPath = new ResPath($"/Shipyard/{buyer:N}/{vesselId}.yml");
        EntityUid ship = default;
        var donorSnapshot = string.Empty;

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);

            void Order(Guid owner, bool recall = false, int slot = -1)
            {
                consoleComp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, consoleComp), actor, owner,
                    new ShipyardConsolePurchaseMessage(vesselId, recall, slot) { Actor = actor }, () => true,
                    (_, deliver) => { deliver(); });
            }

            // Produce a valid stored snapshot for another buyer, to fake a second stored copy.
            Order(donor);
            yard.SaveShips();
            entMan.DeleteEntity(mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner)
                .Single(g => g != map.Grid.Owner));
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            Assert.That(resources.UserData.TryReadAllText(donorPath, out donorSnapshot), Is.True);

            Order(buyer);
            ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            var metadata = server.System<MetaDataSystem>();
            var liveCargo = entMan.SpawnEntity("FoodApple", new EntityCoordinates(ship, 0.5f, 0.5f));
            metadata.SetEntityName(liveCargo, "selected-slot-cargo");
            transform.SetMapCoordinates(ship, new MapCoordinates(new Vector2(100, 100), otherMapId));

            // Add a stored copy of the same vessel in slot 1, as if a donor slot held one.
            resources.UserData.CreateDir(buyerDir);
            using (var writer = resources.UserData.OpenWriteText(storedPath))
                writer.Write(donorSnapshot);

            var state = yard.BuildState(consoleComp, buyer, 1000, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(state.Owned, Has.Count.EqualTo(2));
                Assert.That(state.Owned.Any(o => o.Slot == 0 && o.Deployed), Is.True);
                Assert.That(state.Owned.Any(o => o.Slot == 1 && !o.Deployed), Is.True);
            });

            // Clicking "Return to dock" on the deployed row must store slot 0 without touching slot 1.
            Order(buyer, recall: true, slot: 0);
        });

        await PoolManager.WaitUntil(server,
            () => mapSystem.GetAllGrids(otherMapId).Count() == 0 &&
                  mapSystem.GetAllGrids(map.MapId).Count(g => g.Owner != map.Grid.Owner) == 0, maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(ship), Is.True, "the deployed shuttle grid must be removed from the map");
                Assert.That(resources.UserData.TryReadAllText(returnedPath, out var returned), Is.True,
                    "returning must write the selected slot file");
                Assert.That(returned, Does.Not.Contain("selected-slot-cargo"),
                    "the returned slot must not store loose cargo");
                Assert.That(resources.UserData.TryReadAllText(storedPath, out var stored), Is.True);
                Assert.That(stored, Is.EqualTo(donorSnapshot), "slot 1 must stay untouched");
            });

            var state = yard.BuildState(consoleComp, buyer, 1000, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(state.Owned, Has.Count.EqualTo(2));
                Assert.That(state.Owned.All(o => !o.Deployed), Is.True,
                    "both slots must be stored after returning the deployed one");
            });

            // Recalling slot 0 must restore the live snapshot saved by the return.
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((console, consoleComp), actor, buyer,
                new ShipyardConsolePurchaseMessage(vesselId, true, 0) { Actor = actor }, () => true,
                (_, deliver) => { deliver(); });
            var recalled = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            Assert.That(entMan.EntityQuery<MetaDataComponent>()
                .Any(m => m.EntityName == "selected-slot-cargo" &&
                          entMan.GetComponent<TransformComponent>(m.Owner).GridUid == recalled), Is.False,
                "recalling slot 0 must not restore loose cargo");
        });

        await server.WaitPost(() =>
        {
            var donorDir = new ResPath($"/Shipyard/{donor:N}");
            if (resources.UserData.Exists(buyerDir))
                resources.UserData.Delete(buyerDir);
            if (resources.UserData.Exists(donorDir))
                resources.UserData.Delete(donorDir);
            server.System<ShipyardSystem>().OnRoundRestart(new RoundRestartCleanupEvent());
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(otherMapId);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ForeignFactionShuttlesAreHiddenAndProtected()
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
        var yard = server.System<ShipyardSystem>();
        var map = await pair.CreateTestMap();
        var mapId = map.MapId;
        EntityUid publicConsole = default;
        EntityUid securityConsole = default;
        EntityUid ship = default;
        EntityUid wall = default;
        await server.WaitAssertion(() =>
        {
            var station = entities.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            entities.EnsureComponent<StationDataComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            server.System<SharedTransformSystem>().SetCoordinates(mob, coords);
            publicConsole = entities.SpawnEntity("ComputerShipyardPublic", coords);
            securityConsole = entities.SpawnEntity("ComputerShipyardSecurity", coords);
            entities.EnsureComponent<AccessComponent>(mob).Tags.Add("Security");
            var securityComp = entities.GetComponent<ShipyardConsoleComponent>(securityConsole);
            securityComp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((securityConsole, securityComp), mob, user,
                new ShipyardConsolePurchaseMessage("TestShipyardSecurityVessel") { Actor = mob },
                () => true, (_, deliver) => deliver());
            ship = maps.GetAllGrids(mapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            var shipGrid = entities.GetComponent<MapGridComponent>(ship);
            var change = maps.GetAllTiles(ship, shipGrid).First().GridIndices;
            var center = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);
            wall = entities.SpawnEntity("WallShuttle", center);
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 10), true);

            var publicState = yard.BuildState(entities.GetComponent<ShipyardConsoleComponent>(publicConsole),
                user, 0, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(publicState.Owned, Is.Empty, "Civilian console must not list a security shuttle");
                Assert.That(publicState.SlotsUsed, Is.Zero, "Security shuttles must not consume civilian slots");
            });
            var securityState = yard.BuildState(securityComp, user, 0, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(securityState.Owned, Has.Count.EqualTo(1));
                Assert.That(securityState.Owned[0].Vessel.ToString(), Is.EqualTo("TestShipyardSecurityVessel"));
                Assert.That(securityState.SlotsUsed, Is.EqualTo(1));
                Assert.That(securityState.SlotLimit, Is.EqualTo(1));
            });
        });

        var before = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            // Every foreign-faction action carries a quote that would succeed on the security console.
            entities.EventBus.RaiseLocalEvent(publicConsole,
                new ShipyardConsoleSellMessage("TestShipyardSecurityVessel", 0, 800) { Actor = mob });
            entities.EventBus.RaiseLocalEvent(publicConsole,
                new ShipyardConsoleRepairMessage("TestShipyardSecurityVessel", 0, 100) { Actor = mob });
            entities.EventBus.RaiseLocalEvent(publicConsole,
                new ShipyardConsoleUpgradeMessage("TestShipyardSecurityVessel", 0, ShipyardUpgrade.Shield, 1, 50_000)
                    { Actor = mob });
        });
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entities.Deleted(ship), Is.False, "Civilian console must not sell a security shuttle");
                Assert.That(entities.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.EqualTo(10).Within(0.001),
                    "Civilian console must not repair a security shuttle");
                Assert.That(entities.HasComponent<SectorDeflectorComponent>(ship), Is.False,
                    "Civilian console must not upgrade a security shuttle");
            });
        });
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(before),
            "Rejected foreign-faction actions must not change the wallet");
        await server.WaitAssertion(() =>
        {
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedShuttleEngineUpgradeRefreshesOffer()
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
        await db.ChangePayrollBalance(user, false, 1_000_000);
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var yard = server.System<ShipyardSystem>();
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
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsolePurchaseMessage("Garden") { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > 1, maxTicks: 600);

        var ship = EntityUid.Invalid;
        ShipyardConsoleComponent consoleComp = default!;
        await server.WaitAssertion(() =>
        {
            ship = maps.GetAllGrids(mapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            consoleComp = entities.GetComponent<ShipyardConsoleComponent>(console);
            var initial = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(initial.EngineTier, Is.EqualTo(1));
                Assert.That(initial.EngineCount, Is.EqualTo(4));
                Assert.That(initial.EngineCost, Is.EqualTo(20_000));
                Assert.That(initial.ShieldCost, Is.EqualTo(50_000));
            });
        });

        // Tier 2 engines cost four engines at 5000 credits each.
        var beforeEngines = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Engines, 2, 20_000) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.TryGetComponent<ShipyardDriveComponent>(ship, out var drive) && drive.Tier == 2,
            maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeEngines - 20_000));
        await server.WaitAssertion(() =>
        {
            var afterTier2 = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(afterTier2.EngineTier, Is.EqualTo(2));
                Assert.That(afterTier2.EngineCount, Is.EqualTo(4));
                Assert.That(afterTier2.EngineCost, Is.EqualTo(40_000), "Tier 2 engines must quote the tier 3 upgrade");
                Assert.That(afterTier2.ShieldCost, Is.EqualTo(50_000), "Shield offer must survive the engine upgrade");
            });
        });

        // Repeating the already installed tier with its old quote must be rejected without a charge.
        var afterTier2Credits = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Engines, 2, 20_000) { Actor = mob });
        });
        await pair.RunTicksSync(20);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterTier2Credits));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<ShipyardDriveComponent>(ship).Tier, Is.EqualTo(2));
        });

        // Tier 3 engines cost four engines at 10000 credits each.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Engines, 3, 40_000) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.GetComponent<ShipyardDriveComponent>(ship).Tier == 3,
            maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterTier2Credits - 40_000));
        await server.WaitAssertion(() =>
        {
            var maxed = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(maxed.EngineTier, Is.EqualTo(3));
                Assert.That(maxed.EngineCost, Is.Zero, "Maxed engines must not offer another upgrade");
                Assert.That(maxed.ShieldCost, Is.EqualTo(50_000));
            });
        });

        // Installing the shield clears its offer and keeps the upgraded sale value.
        var beforeShield = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Shield, 1, 50_000) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.TryGetComponent<SectorDeflectorComponent>(ship, out var shield) && shield.ShuttleTier == 1,
            maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeShield - 50_000));
        await server.WaitAssertion(() =>
        {
            var shielded = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(shielded.ShieldTier, Is.EqualTo(1));
                Assert.That(shielded.ShieldCost, Is.Zero, "Installed shield must not be offered again");
                Assert.That(shielded.EngineCost, Is.Zero);
                // (38000 base + 50000 shield + 4 * 15000 engines) * 80% = 118400 credits.
                Assert.That(shielded.SellPrice, Is.EqualTo(118_400));
            });
        });

        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleSellMessage("Garden", 0, 118_400) { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() == 1, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits,
            Is.EqualTo(beforeShield - 50_000 + 118_400));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedShuttleArmamentUpgradeSequence()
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
        await db.ChangePayrollBalance(user, false, 1_000_000);
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var yard = server.System<ShipyardSystem>();
        var appearance = server.System<SharedAppearanceSystem>();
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
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsolePurchaseMessage("Garden") { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > 1, maxTicks: 600);

        var ship = EntityUid.Invalid;
        EntityUid machineGun = default;
        EntityUid laser = default;
        await server.WaitPost(() =>
        {
            ship = maps.GetAllGrids(mapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            var shipGrid = entities.GetComponent<MapGridComponent>(ship);
            var tiles = maps.GetAllTiles(ship, shipGrid).ToArray();
            var xform = server.System<SharedTransformSystem>();
            machineGun = entities.SpawnEntity("MiniShuttleMachineGun",
                new EntityCoordinates(ship, tiles[0].GridIndices.X + 0.5f, tiles[0].GridIndices.Y + 0.5f));
            xform.AnchorEntity(machineGun);
            laser = entities.SpawnEntity("MiniShuttleLaser",
                new EntityCoordinates(ship, tiles[^1].GridIndices.X + 0.5f, tiles[^1].GridIndices.Y + 0.5f));
            xform.AnchorEntity(laser);
            entities.GetComponent<BasicEntityAmmoProviderComponent>(machineGun).Count = 9;
            entities.GetComponent<RechargeBasicEntityAmmoComponent>(machineGun).NextCharge = null;
        });
        await server.WaitIdleAsync();

        ShipyardConsoleComponent consoleComp = default!;
        await server.WaitAssertion(() =>
        {
            consoleComp = entities.GetComponent<ShipyardConsoleComponent>(console);
            var initial = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(initial.ArmamentTier, Is.EqualTo(1));
                Assert.That(initial.ArmamentCount, Is.EqualTo(2));
                Assert.That(initial.ArmamentCost, Is.EqualTo(20_000));
                // 38000 base * 80% = 30400 with no upgrades yet.
                Assert.That(initial.SellPrice, Is.EqualTo(30_400));
            });
        });

        // Two turrets at 10000 credits each for Mk II.
        var beforeTier2 = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Armament, 2, 20_000) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.TryGetComponent<ShuttleTurretTierComponent>(machineGun, out var a) && a.Tier == 2 &&
                  entities.TryGetComponent<ShuttleTurretTierComponent>(laser, out var b) && b.Tier == 2,
            maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeTier2 - 20_000));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<BasicEntityAmmoProviderComponent>(machineGun).Proto?.Id,
                Is.EqualTo("BulletShuttleMachineGunMk2"));
            Assert.That(entities.GetComponent<BasicEntityAmmoProviderComponent>(machineGun).Count, Is.EqualTo(9),
                "live upgrade must preserve loaded ammo");
            Assert.That(entities.GetComponent<BatteryAmmoProviderComponent>(laser).Prototype.Id,
                Is.EqualTo("BulletShuttleLaserMk2"));
            Assert.That(appearance.TryGetData<int>(machineGun, ShuttleTurretTierVisuals.Tier, out var tier), Is.True);
            Assert.That(tier, Is.EqualTo(2));
            var afterTier2 = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(afterTier2.ArmamentTier, Is.EqualTo(2));
                Assert.That(afterTier2.ArmamentCost, Is.EqualTo(40_000));
                // (38000 base + 20000 armament) * 80% = 46400.
                Assert.That(afterTier2.SellPrice, Is.EqualTo(46_400));
            });
        });

        // Repeating the installed tier with its old quote must be rejected without a charge.
        var afterTier2 = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Armament, 2, 20_000) { Actor = mob });
        });
        await pair.RunTicksSync(20);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterTier2));

        // Two turrets at 20000 credits each for Mk III.
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleUpgradeMessage("Garden", 0, ShipyardUpgrade.Armament, 3, 40_000) { Actor = mob });
        });
        await PoolManager.WaitUntil(server,
            () => entities.GetComponent<ShuttleTurretTierComponent>(machineGun).Tier == 3 &&
                  entities.GetComponent<ShuttleTurretTierComponent>(laser).Tier == 3,
            maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(afterTier2 - 40_000));
        await server.WaitAssertion(() =>
        {
            Assert.That(entities.GetComponent<BasicEntityAmmoProviderComponent>(machineGun).Proto?.Id,
                Is.EqualTo("BulletShuttleMachineGunMk3"));
            Assert.That(entities.GetComponent<BatteryAmmoProviderComponent>(laser).Prototype.Id,
                Is.EqualTo("BulletShuttleLaserMk3"));
            var maxed = yard.BuildState(consoleComp, user, 0, true, false).Owned.Single();
            Assert.Multiple(() =>
            {
                Assert.That(maxed.ArmamentTier, Is.EqualTo(3));
                Assert.That(maxed.ArmamentCost, Is.Zero, "maxed armament must not offer another tier");
                // (38000 base + 60000 armament) * 80% = 78400.
                Assert.That(maxed.SellPrice, Is.EqualTo(78_400));
            });
        });

        // Selling refunds the invested armament value at 80%.
        var beforeSell = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleSellMessage("Garden", 0, 78_400) { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() == 1, maxTicks: 600);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeSell + 78_400));

        await pair.CleanReturnAsync();
    }

    [Test]
    public void RepairBlockedPastFortyPercent()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ShipyardSystem.IsRepairBlockedByMissingParts(2, 5), Is.False,
                "exactly 40% damaged must stay repairable");
            Assert.That(ShipyardSystem.IsRepairBlockedByMissingParts(3, 7), Is.True,
                "more than 40% damaged must count as lost");
            Assert.That(ShipyardSystem.IsRepairBlockedByMissingParts(40, 100), Is.False);
            Assert.That(ShipyardSystem.IsRepairBlockedByMissingParts(41, 100), Is.True);
            Assert.That(ShipyardSystem.IsRepairBlockedByMissingParts(1, 0), Is.False,
                "a vessel without a blueprint must not be blocked by part counts");
        });
    }

    [Test]
    public async Task RepairRejectedWhenMoreThan40PercentStructureIsLost()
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
        await db.ChangePayrollBalance(user, false, 1_000_000);
        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var shop = server.System<ShipyardShopSystem>();
        var vesselProto = prototypes.Index<VesselPrototype>("TestShipyardVessel");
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
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsolePurchaseMessage("TestShipyardVessel") { Actor = mob });
        });
        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > 1, maxTicks: 600);

        var ship = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            ship = maps.GetAllGrids(mapId).Select(g => g.Owner).Single(g => g != map.Grid.Owner);
            var plating = tileDefs["Plating"];
            var grid = entities.GetComponent<MapGridComponent>(ship);
            var toDelete = new List<EntityUid>();
            void Collect(EntityUid parent)
            {
                var children = entities.GetComponent<TransformComponent>(parent).ChildEnumerator;
                while (children.MoveNext(out var child))
                {
                    var xform = entities.GetComponent<TransformComponent>(child);
                    if (!xform.Anchored && !entities.HasComponent<AnchorableComponent>(child))
                        continue;
                    Collect(child);
                    toDelete.Add(child);
                }
            }
            Collect(ship);
            foreach (var child in toDelete)
                entities.DeleteEntity(child);
            foreach (var tileRef in maps.GetAllTiles(ship, grid).ToList())
                maps.SetTile(ship, grid, tileRef.GridIndices, new Tile(plating.TileId));
        });
        await server.WaitIdleAsync();

        // Deployed shuttle: the console must reject repair without charging credits.
        var beforeDeployed = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        var consoleComp = entities.GetComponent<ShipyardConsoleComponent>(console);
        await server.WaitAssertion(() =>
        {
            var quoted = server.System<ShipyardSystem>().BuildState(consoleComp, user, 0, true, false)
                .Owned.Single(o => o.Vessel == "TestShipyardVessel").RepairCost;
            Assert.That(quoted, Is.GreaterThan(0));
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleRepairMessage("TestShipyardVessel", 0, quoted) { Actor = mob });
        });
        await pair.RunTicksSync(20);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeDeployed),
            "repair of a shuttle missing more than 40% of its structure must not charge credits");
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<ShipyardSystem>().TryRepairDeployed(ship, vesselProto), Is.False,
                "too-damaged deployed shuttles must not be repaired");
        });

        // Stored snapshot: save the wreck, then verify both direct and console repairs reject it.
        var path = new ResPath($"/Shipyard/{user:N}/TestShipyardVessel.yml");
        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            yard.SaveShips();
            Assert.That(resources.UserData.Exists(path), Is.True);
            Assert.That(shop.TryRepairStoredShip(path, vesselProto), Is.False,
                "too-damaged stored shuttles must not be repaired");
            entities.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
        });
        var beforeStored = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        await server.WaitAssertion(() =>
        {
            var quoted = server.System<ShipyardSystem>().BuildState(consoleComp, user, 0, true, false)
                .Owned.Single(o => o.Vessel == "TestShipyardVessel").RepairCost;
            Assert.That(quoted, Is.GreaterThan(0));
            entities.EventBus.RaiseLocalEvent(console,
                new ShipyardConsoleRepairMessage("TestShipyardVessel", 0, quoted) { Actor = mob });
        });
        await pair.RunTicksSync(20);
        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(beforeStored),
            "repair of a too-damaged stored shuttle must not charge credits");
        await server.WaitAssertion(() =>
        {
            var root = ShipyardShopSystem.ReadSnapshot(resources, path);
            Assert.That(root, Is.Not.Null);
            Assert.That(ShipyardShopSystem.GetStoredDamage(root!, prototypes), Is.GreaterThan(0),
                "a blocked repair must leave the stored damage intact");
            if (resources.UserData.Exists(path))
                resources.UserData.Delete(path);
            var directory = new ResPath($"/Shipyard/{user:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }
}
