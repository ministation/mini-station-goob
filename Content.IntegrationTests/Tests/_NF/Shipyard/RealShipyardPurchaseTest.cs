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
using Content.Server._Mini.ShipyardShop;
using Content.Server._Mini.TypanWar;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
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
using Robust.Shared.EntitySerialization.Systems;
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
    [TestCase("Anchor", 132000, true)]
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
        var prototypes = server.ResolveDependency<IPrototypeManager>();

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
            var originalFlags = mapSystem.GetTileRef(ship, shipGrid, change).Tile.Flags;
            var modifiedFlags = (byte) (originalFlags == 1 ? 2 : 1);
            mapSystem.SetTile(ship, entMan.GetComponent<MapGridComponent>(ship), change, new Tile(tileDef.TileId, modifiedFlags));
            var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
            metadata.SetEntityName(wall, uniqueName + "-wall");
            var blunt = prototypes.Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
            Assert.That(entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.Positive);

            // Improvements survive; items, damage, name and tile edits must be reset to the blueprint.
            var shieldTier = prototypes.Index<VesselPrototype>(vessel).Category == VesselSize.Large ? 2 : 1;
            entMan.EnsureComponent<SectorDeflectorComponent>(ship).ShuttleTier = shieldTier;
            entMan.EnsureComponent<ShipyardDriveComponent>(ship).Tier = 2;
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
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == uniqueName + "-wall"), Is.False,
                "damaged walls must not survive recall");
            Assert.That(mapSystem.GetTileRef(restored, entMan.GetComponent<MapGridComponent>(restored), change).Tile.Flags,
                Is.EqualTo(originalFlags), "modified tiles must be restored from the blueprint");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == uniqueName &&
                entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.False,
                "loose items must not survive recall");
            Assert.That(entMan.GetComponent<SectorDeflectorComponent>(restored).ShuttleTier, Is.EqualTo(shieldTier),
                "shield upgrades must survive recall");
            Assert.That(entMan.GetComponent<ShipyardDriveComponent>(restored).Tier, Is.EqualTo(2),
                "engine upgrades must survive recall");
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            mapSystem.DeleteMap(outpostMapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedExpeditionShuttleReturnsToRealOutposts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var loader = server.System<MapLoaderSystem>();
        var transform = server.System<SharedTransformSystem>();
        var docking = server.System<DockingSystem>();
        var yard = server.System<ShipyardSystem>();

        EntityUid station = default;
        EntityUid trademallGrid = default;
        EntityUid lodgeGrid = default;
        EntityUid actor = default;
        EntityUid trademallConsole = default;
        EntityUid lodgeConsole = default;
        MapId otherMapId = default;

        await server.WaitPost(() =>
        {
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, map.Grid.Owner);

            if (loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/trademall.yml"),
                    out var trademall, offset: new Vector2(500, 0)))
            {
                trademallGrid = trademall!.Value.Owner;
                stationSystem.AddGridToStation(station, trademallGrid);
            }

            if (loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/lodge.yml"),
                    out var lodge, offset: new Vector2(0, 500)))
            {
                lodgeGrid = lodge!.Value.Owner;
                stationSystem.AddGridToStation(station, lodgeGrid);
            }

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
            mapSystem.CreateMap(out otherMapId);
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(trademallGrid, Is.Not.EqualTo(default(EntityUid)), "trademall map must load");
                Assert.That(lodgeGrid, Is.Not.EqualTo(default(EntityUid)), "lodge map must load");
            });

            EntityUid FindConsole(EntityUid grid, string prototype)
            {
                var consoles = entMan.EntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
                while (consoles.MoveNext(out var uid, out _, out var xform))
                {
                    if (xform.GridUid == grid &&
                        entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == prototype)
                        return uid;
                }

                return EntityUid.Invalid;
            }

            trademallConsole = FindConsole(trademallGrid, "ComputerShipyardPublic");
            lodgeConsole = FindConsole(lodgeGrid, "ComputerTabletopShipyardExpedition");
            Assert.Multiple(() =>
            {
                Assert.That(trademallConsole, Is.Not.EqualTo(EntityUid.Invalid),
                    "trademall must have its real public shipyard console");
                Assert.That(lodgeConsole, Is.Not.EqualTo(EntityUid.Invalid),
                    "lodge must have its real expedition shipyard console");
            });

            const string vessel = "Charon";
            const int price = 85_000;
            var buyer = Guid.NewGuid();
            var credits = 200_000;

            void Pay(int cost, Func<bool> deliver)
            {
                if (credits < cost)
                    return;
                credits -= cost;
                if (!deliver())
                    credits += cost;
            }

            void Order(EntityUid console, bool recall, int slot = -1)
            {
                var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                comp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, comp), actor, buyer,
                    new ShipyardConsolePurchaseMessage(vessel, recall, slot) { Actor = actor }, () => true, Pay);
            }

            bool IsDockedTo(EntityUid ship, EntityUid targetGrid)
            {
                var docks = entMan.EntityQueryEnumerator<DockingComponent, TransformComponent>();
                while (docks.MoveNext(out _, out var dock, out var xform))
                {
                    if (xform.GridUid == ship && dock.DockedWith is { } other &&
                        entMan.GetComponent<TransformComponent>(other).GridUid == targetGrid)
                        return true;
                }

                return false;
            }

            var gridsBefore = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
            Order(lodgeConsole, recall: false);
            Assert.That(credits, Is.EqualTo(200_000 - price));
            var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => !gridsBefore.Contains(g));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.EqualTo(map.MapId));
                Assert.That(IsDockedTo(ship, lodgeGrid), Is.True,
                    "an expedition shuttle bought at the lodge must dock there");
            });

            docking.UndockDocks(ship);
            transform.SetMapCoordinates(ship, new MapCoordinates(new Vector2(100, 100), otherMapId));
            Assert.That(mapSystem.GetAllGrids(otherMapId).Count(), Is.EqualTo(1));

            // The public console at the trade mall returns a deployed expedition shuttle to the mall.
            Order(trademallConsole, recall: true, slot: 0);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(200_000 - price), "return must not charge credits");
                Assert.That(mapSystem.GetAllGrids(otherMapId).Count(), Is.Zero);
                Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.EqualTo(map.MapId));
                Assert.That(IsDockedTo(ship, trademallGrid), Is.True,
                    "the public trade mall console must dock a returned expedition shuttle");
                Assert.That(stationSystem.GetOwningStation(ship), Is.EqualTo(station));
            });

            // The expedition lodge console still returns the deployed shuttle to its own grid.
            docking.UndockDocks(ship);
            transform.SetMapCoordinates(ship, new MapCoordinates(new Vector2(100, 100), otherMapId));
            Order(lodgeConsole, recall: true, slot: 0);
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(200_000 - price), "return must not charge credits");
                Assert.That(mapSystem.GetAllGrids(otherMapId).Count(), Is.Zero);
                Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.EqualTo(map.MapId));
                Assert.That(IsDockedTo(ship, lodgeGrid), Is.True,
                    "the expedition lodge console must dock a returned expedition shuttle");
                Assert.That(stationSystem.GetOwningStation(ship), Is.EqualTo(station));
            });

            yard.OnRoundRestart(new RoundRestartCleanupEvent());
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            if (entMan.EntityExists(trademallGrid))
                entMan.DeleteEntity(trademallGrid);
            if (entMan.EntityExists(lodgeGrid))
                entMan.DeleteEntity(lodgeGrid);
            mapSystem.DeleteMap(otherMapId);
        });

        await pair.CleanReturnAsync();
    }
}
