// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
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


[TestFixture]
public sealed class RealShipyardPurchaseTest
{
    [TestCase("Garden", 38000, false)]
    [TestCase("Loader", 29000, false)]
    [TestCase("McDelivery", 16000, false)]
    [TestCase("Placebo", 26500, false)]
    [TestCase("Prospector", 30000, false)]
    [TestCase("PTS", 25500, false)]
    [TestCase("Tyne", 30000, false)]
    [TestCase("Aegis", 52500, true)]
    [TestCase("Anchor", 132000, true)]
    [TestCase("Brigand", 67600, true)]
    [TestCase("Charon", 85000, true)]
    [TestCase("DecadeDove", 58000, true)]
    [TestCase("Dragonfly", 68500, true)]
    [TestCase("Pathfinder", 50000, true)]
    [TestCase("Sprinter", 60000, true)]
    public async Task PurchaseRealVessel(string vessel, int price, bool expedition)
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
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, price + 1000);

            consolePublic = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            consoleExpedition = entMan.SpawnEntity("ComputerTabletopShipyardExpedition", new EntityCoordinates(outpostGrid, 0.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var buyer = Guid.NewGuid();
            var credits = price + 1000;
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

            Purchase(expedition ? consoleExpedition : consolePublic, vessel);
            Assert.That(Balance(), Is.EqualTo(1000), vessel);
            var target = expedition ? outpostMapId : map.MapId;
            var home = expedition ? outpostGrid : map.Grid.Owner;
            var ship = mapSystem.GetAllGrids(target).Select(g => g.Owner).Single(g => g != home);
            Assert.That(entMan.HasComponent<ShuttleComponent>(ship), Is.True);
            Assert.That(entMan.HasComponent<Content.Shared._NF.Shuttles.FTLDriveComponent>(ship), Is.True);
            if (expedition)
                Assert.That(stationSystem.GetOwningStation(ship), Is.EqualTo(station));

            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(price + 1000));
            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
            var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);
            var marker = entMan.SpawnEntity("FoodApple", tileCentre);
            var metadata = server.System<MetaDataSystem>();
            var uniqueName = Guid.NewGuid().ToString();
            metadata.SetEntityName(marker, uniqueName);
            mapSystem.SetTile(ship, entMan.GetComponent<MapGridComponent>(ship), change, new Tile(tileDef.TileId, 1));
            var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
            metadata.SetEntityName(wall, uniqueName + "-wall");
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
            var damage = entMan.GetComponent<DamageableComponent>(wall).TotalDamage;
            Assert.That(damage.Float(), Is.Positive);
            yard.SaveShips();
            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            var terminal = expedition ? consoleExpedition : consolePublic;
            var comp = entMan.GetComponent<ShipyardConsoleComponent>(terminal);
            void Recall(Guid user)
            {
                comp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((terminal, comp), actor, user,
                    new ShipyardConsolePurchaseMessage(vessel, true) { Actor = actor }, () => true, Pay);
            }

            Recall(Guid.NewGuid());
            Assert.That(mapSystem.GetAllGrids(target).Count(), Is.EqualTo(1));
            Recall(buyer);
            Recall(buyer);
            var restored = mapSystem.GetAllGrids(target).Select(g => g.Owner).Single(g => g != home);
            Assert.That(Balance(), Is.EqualTo(1000));
            Assert.That(entMan.HasComponent<Content.Shared._NF.Shuttles.FTLDriveComponent>(restored), Is.True);
            if (expedition)
                Assert.That(stationSystem.GetOwningStation(restored), Is.EqualTo(station));
            Assert.That(entMan.EntityQuery<ThrusterComponent>().Any(t =>
                entMan.GetComponent<TransformComponent>(t.Owner).GridUid == restored), Is.True);
            Assert.That(entMan.EntityQuery<ShuttleConsoleComponent>().Any(t =>
                entMan.GetComponent<TransformComponent>(t.Owner).GridUid == restored), Is.True);
            var restoredWall = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == uniqueName + "-wall");
            Assert.That(entMan.GetComponent<DamageableComponent>(restoredWall.Owner).TotalDamage, Is.EqualTo(damage));
            Assert.That(mapSystem.GetTileRef(restored, entMan.GetComponent<MapGridComponent>(restored), change).Tile.Flags,
                Is.EqualTo(1));
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == uniqueName &&
                entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True);
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(outpostMapId);
        });

        await pair.CleanReturnAsync();
    }
}
