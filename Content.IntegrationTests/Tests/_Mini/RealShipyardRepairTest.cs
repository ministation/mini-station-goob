// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Database;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Light.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Goobstation.Shared.GPS;
using Content.Goobstation.Shared.GPS.Components;
using Content.Shared.Access.Components;
using Content.Shared.Atmos;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Light.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class RealShipyardRepairTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: vessel
  id: TestShipyardTurretVessel
  parent: BaseVessel
  name: Test Turret Vessel
  description: A small turret shuttle used by shipyard repair tests.
  price: 1000
  category: Small
  group: Shipyard
  shuttlePath: /Maps/_Mini/Shuttles/typan_drop_shuttle.yml
";

    [Test]
    public async Task ShipMarketTransfersStoredShipAndCreditsOnce()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var shop = server.System<ShipyardShopSystem>();
        var db = server.ResolveDependency<IServerDbManager>();
        var files = server.ResolveDependency<IResourceManager>().UserData;
        var seller = new NetUserId(Guid.NewGuid());
        var buyer = new NetUserId(Guid.NewGuid());
        const string vessel = "TestShipyardTurretVessel";
        var source = ShipyardSystem.Slot(seller.UserId, vessel, 1);
        var target = ShipyardSystem.Slot(buyer.UserId, vessel);
        const string snapshot = "meta: {format: 7}\nentities: []\n";
        Task check = null!;
        await server.WaitPost(() => check = CheckAsync());
        await PoolManager.WaitUntil(server, () => check.IsCompleted);
        await check;
        await pair.CleanReturnAsync();

        async Task CheckAsync()
        {
            files.CreateDir(source.Directory);
            using (var writer = files.OpenWriteText(source))
                writer.Write(snapshot);
            var balance = (await db.ChangePayrollBalance(buyer.UserId, false, 0))!.Value.Credits;
            var before = (await db.ChangePayrollBalance(seller.UserId, false, 0))!.Value.Credits;
            var price = balance + 1;
            var lot = shop.ListShip(seller, "Seller", new ShipMarketListRequestEvent(vessel, 1, price))!;
            var buy = new ShipMarketPurchaseRequestEvent(seller, vessel, 1, price, lot.ListingId);
            Assert.That(await shop.PurchaseShip(seller, buy), Is.EqualTo("ship-market-stale"));
            Assert.That(await shop.PurchaseShip(buyer, buy), Is.EqualTo("ship-market-unpaid"));
            Assert.That(files.Exists(source), Is.True);
            Assert.That(files.Exists(target), Is.False);
            await db.ChangePayrollBalance(buyer.UserId, false, 1);
            Assert.That(await shop.PurchaseShip(buyer, buy), Is.Null);
            Assert.That(await shop.PurchaseShip(buyer, buy), Is.EqualTo("ship-market-stale"));
            Assert.That(files.Exists(source), Is.False);
            Assert.That(files.TryReadAllText(target, out var saved), Is.True);
            Assert.That(saved, Is.EqualTo(snapshot));
            Assert.That((await db.ChangePayrollBalance(buyer.UserId, false, 0))?.Credits, Is.Zero);
            Assert.That((await db.ChangePayrollBalance(seller.UserId, false, 0))?.Credits, Is.EqualTo(before + price));
        }
    }

    [Test]
    public async Task RepairedSavedShipRecallsFullyRepaired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var resources = server.ResolveDependency<IResourceManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            const string vessel = "Garden";
            const int price = 38000;
            var yard = server.System<ShipyardSystem>();
            var shop = server.System<ShipyardShopSystem>();
            var prototypes = server.ResolveDependency<IPrototypeManager>();
            var vesselProto = prototypes.Index<VesselPrototype>(vessel);
            var buyer = Guid.NewGuid();
            var credits = 100_000;

            void Pay(int cost, Func<bool> deliver)
            {
                if (credits < cost)
                    return;
                credits -= cost;
                if (!deliver())
                    credits += cost;
            }

            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            void Order(string id, bool recall = false)
            {
                consoleComp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, consoleComp), actor, buyer,
                    new ShipyardConsolePurchaseMessage(id, recall) { Actor = actor }, () => true, Pay);
            }

            Order(vessel);
            Assert.That(credits, Is.EqualTo(100_000 - price));
            var home = map.Grid.Owner;
            var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);

            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
            var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);
            var marker = entMan.SpawnEntity("FoodApple", tileCentre);
            var metadata = server.System<MetaDataSystem>();
            var uniqueName = Guid.NewGuid().ToString();
            metadata.SetEntityName(marker, uniqueName + "-loose");
            mapSystem.SetTile(ship, shipGrid, change, new Tile(tileDef.TileId, 1));
            double expectedDamage = ShipyardShopSystem.StructuralDamagePerPart;
            var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
            metadata.SetEntityName(wall, uniqueName + "-wall");
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
            expectedDamage += entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float();
            Assert.That(expectedDamage, Is.Positive);

            // A broken lamp is structural damage that must survive the snapshot and be repaired.
            var lightSystem = server.System<PoweredLightSystem>();
            var lightBulbSystem = server.System<LightBulbSystem>();
            EntityUid lamp = default;
            var lights = entMan.EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
            while (lights.MoveNext(out var lampUid, out var poweredLight, out var lampXform))
            {
                if (lampXform.GridUid != ship || !lampXform.Anchored ||
                    lightSystem.GetBulb(lampUid, poweredLight) is not { } bulbUid)
                    continue;

                metadata.SetEntityName(lampUid, uniqueName + "-lamp");
                lightBulbSystem.SetState(bulbUid, LightBulbState.Broken, entMan.GetComponent<LightBulbComponent>(bulbUid));
                lamp = lampUid;
                expectedDamage += ShipyardShopSystem.LampDamage;
                break;
            }
            Assert.That(lamp, Is.Not.EqualTo(EntityUid.Invalid), "Garden must have a lit powered light");

            yard.SaveShips();
            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            var stored = yard.GetStoredShipFiles(buyer);
            Assert.That(stored, Has.Count.EqualTo(1), "the bought vessel must be stored in the hangar");
            var path = stored[0].Path;
            Assert.That(resources.UserData.TryReadAllText(path, out var beforeRepair), Is.True);
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(beforeRepair)), Is.EqualTo(expectedDamage).Within(0.001),
                "the saved ship must remember wall damage, the broken lamp and exclude loose items");
            Assert.That(beforeRepair, Does.Not.Contain(uniqueName + "-loose"), "loose items must not persist");

            Assert.That(shop.TryRepairStoredShip(path, vesselProto), Is.True);
            Assert.That(resources.UserData.TryReadAllText(path, out var afterRepair), Is.True);
            Assert.That(afterRepair, Does.Not.Contain("StoredShipDamageComponent"));
            Assert.That(afterRepair, Does.Not.Contain("startingState: Broken"), "stored repair must fix broken lamps");
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(afterRepair)), Is.Zero);

            Order(vessel, recall: true);
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            var restoredWall = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == uniqueName + "-wall");
            Assert.That(entMan.GetComponent<DamageableComponent>(restoredWall.Owner).TotalDamage.Float(), Is.Zero,
                "a repaired vessel must be recalled without its saved damage");
            var restoredLamp = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == uniqueName + "-lamp").Owner;
            var restoredBulb = lightSystem.GetBulb(restoredLamp);
            Assert.That(restoredBulb, Is.Not.Null, "the repaired vessel must keep its light bulb");
            Assert.That(entMan.GetComponent<LightBulbComponent>(restoredBulb!.Value).State, Is.EqualTo(LightBulbState.Normal),
                "a repaired vessel must be recalled with working lamps");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == uniqueName + "-loose"), Is.False,
                "loose items must not be restored from the snapshot");
            Assert.That(restored, Is.Not.EqualTo(ship));

            var directory = new Robust.Shared.Utility.ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RepairedStoredShipRestoresDestroyedWallsAndFloors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var plating = tileDefs["Plating"];

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDefs["Plating"].TileId));
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            const string vessel = "Garden";
            const int price = 38000;
            var yard = server.System<ShipyardSystem>();
            var shop = server.System<ShipyardShopSystem>();
            var vesselProto = prototypes.Index<VesselPrototype>(vessel);
            var buyer = Guid.NewGuid();
            var credits = 100_000;

            void Pay(int cost, Func<bool> deliver)
            {
                if (credits < cost)
                    return;
                credits -= cost;
                if (!deliver())
                    credits += cost;
            }

            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            void Order(bool recall = false)
            {
                consoleComp.NextPurchaseTime = TimeSpan.Zero;
                yard.Order((console, consoleComp), actor, buyer,
                    new ShipyardConsolePurchaseMessage(vessel, recall) { Actor = actor }, () => true, Pay);
            }

            Order();
            Assert.That(credits, Is.EqualTo(100_000 - price));
            var home = map.Grid.Owner;
            var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var metadata = server.System<MetaDataSystem>();
            var atmosphere = server.System<AtmosphereSystem>();
            var puddleSystem = server.System<PuddleSystem>();

            // An intact vessel must not be reported as missing any blueprint parts.
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.False,
                "an intact shuttle must not need structural repair");

            var wall = entMan.EntityQuery<MetaDataComponent>(true)
                .Select(m => m.Owner)
                .First(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WallShuttle" &&
                              entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                              entMan.GetComponent<TransformComponent>(uid).Anchored);
            var wallXform = entMan.GetComponent<TransformComponent>(wall);
            var wallPosition = wallXform.LocalPosition;
            var wallTile = new Vector2i((int) MathF.Floor(wallPosition.X),
                (int) MathF.Floor(wallPosition.Y));

            var floor = mapSystem.GetAllTiles(ship, shipGrid)
                .First(t => tileDefs[t.Tile.TypeId].ID.StartsWith("Floor", StringComparison.Ordinal));
            var floorTile = floor.GridIndices;
            var originalFloor = floor.Tile;
            var floorCoords = new EntityCoordinates(ship, floorTile.X + 0.5f, floorTile.Y + 0.5f);

            // Repair must fix broken lamps and be offered even when only a lamp is broken.
            var lightSystem = server.System<PoweredLightSystem>();
            var lightBulbSystem = server.System<LightBulbSystem>();
            var lamps = entMan.EntityQueryEnumerator<PoweredLightComponent, TransformComponent>();
            EntityUid earlyLamp = default;
            EntityUid earlyBulb = default;
            while (lamps.MoveNext(out var lampUid, out var poweredLight, out var lampXform))
            {
                if (lampXform.GridUid != ship || !lampXform.Anchored ||
                    lightSystem.GetBulb(lampUid, poweredLight) is not { } bulbUid)
                    continue;

                earlyLamp = lampUid;
                earlyBulb = bulbUid;
                break;
            }
            Assert.That(earlyLamp, Is.Not.EqualTo(EntityUid.Invalid), "Garden must have a lit powered light");
            lightBulbSystem.SetState(earlyBulb, LightBulbState.Broken, entMan.GetComponent<LightBulbComponent>(earlyBulb));
            var lampState = yard.BuildState(consoleComp, buyer, credits, true, false).Owned.Single(o => o.Vessel == vessel);
            Assert.Multiple(() =>
            {
                Assert.That(lampState.Damage, Is.EqualTo(1), "a broken lamp must make the shuttle show repairable damage");
                Assert.That(lampState.RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(ShipyardShopSystem.LampDamage)),
                    "repair must be offered for a broken lamp");
            });
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.True, "repair must fix a broken lamp");
            Assert.That(entMan.GetComponent<LightBulbComponent>(earlyBulb).State, Is.EqualTo(LightBulbState.Normal),
                "broken lamp must be repaired");
            Assert.That(yard.BuildState(consoleComp, buyer, credits, true, false).Owned.Single(o => o.Vessel == vessel).Damage,
                Is.Zero, "a repaired lamp must not leave repairable damage");

            // Repair must clean litter and puddles even without structural damage.
            var earlyTrash = entMan.SpawnEntity("TrashBananaPeel", floorCoords);
            var earlyAssembly = entMan.SpawnEntity("AirlockAssembly", floorCoords);
            Assert.That(puddleSystem.TrySpillAt(floorCoords, new Solution("Water", FixedPoint2.New(20)), out var earlyPuddle),
                Is.True);
            var messState = yard.BuildState(consoleComp, buyer, credits, true, false).Owned.Single(o => o.Vessel == vessel);
            Assert.That(messState.Damage, Is.GreaterThanOrEqualTo(3), "puddles, cleanable litter and airlock assemblies must show repairable damage");
            Assert.That(messState.RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(messState.Damage)),
                "repair must be offered for mess");
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.True, "repair must clean mess without structural damage");
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(earlyTrash), Is.True, "repair must remove cleanable litter");
                Assert.That(entMan.Deleted(earlyPuddle), Is.True, "repair must remove puddles");
                Assert.That(entMan.Deleted(earlyAssembly), Is.True, "repair must remove airlock assemblies");
            });
            Assert.That(yard.BuildState(consoleComp, buyer, credits, true, false).Owned.Single(o => o.Vessel == vessel).Damage,
                Is.Zero, "a cleaned shuttle must not show repairable damage");

            var prefix = Guid.NewGuid().ToString();
            var passengerName = prefix + "-passenger";
            var appleName = prefix + "-apple";
            var crateName = prefix + "-crate";
            var gpsName = prefix + "-gps";
            var shipName = prefix + "-ship";
            var passenger = entMan.SpawnEntity("MobHuman", floorCoords);
            metadata.SetEntityName(passenger, passengerName);
            var apple = entMan.SpawnEntity("FoodApple", floorCoords);
            metadata.SetEntityName(apple, appleName);
            var crate = entMan.SpawnEntity("CrateGenericSteel", floorCoords);
            metadata.SetEntityName(crate, crateName);
            var gps = entMan.SpawnEntity("HandheldGPSBasic", floorCoords);
            metadata.SetEntityName(gps, gpsName);
            var gpsComp = entMan.GetComponent<GPSComponent>(gps);
            gpsComp.GpsEntries.Add(new GpsEntry(default, "test", null, false, Color.White,
                new MapCoordinates(Vector2.Zero, map.MapId)));
            gpsComp.TrackedEntity = entMan.GetNetEntity(gps);
            metadata.SetEntityName(ship, shipName);

            var trashName = prefix + "-trash";
            var puddleName = prefix + "-puddle";
            var cigaretteName = prefix + "-cigarette";
            var cashName = prefix + "-cash";
            var trash = entMan.SpawnEntity("TrashBananaPeel", floorCoords);
            metadata.SetEntityName(trash, trashName);
            Assert.That(puddleSystem.TrySpillAt(floorCoords, new Solution("Water", FixedPoint2.New(20)), out var puddle),
                Is.True);
            metadata.SetEntityName(puddle, puddleName);
            var cigarette = entMan.SpawnEntity("Cigarette", floorCoords);
            metadata.SetEntityName(cigarette, cigaretteName);
            var cash = entMan.SpawnEntity("SpaceCash", floorCoords);
            metadata.SetEntityName(cash, cashName);

            var airAlarm = entMan.EntityQuery<MetaDataComponent>(true)
                .Select(m => m.Owner)
                .First(uid => entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                              entMan.TryGetComponent<DeviceListComponent>(uid, out var list) && list.Devices.Count > 0);
            var airAlarmProto = entMan.GetComponent<MetaDataComponent>(airAlarm).EntityPrototype!.ID;
            var airAlarmPosition = entMan.GetComponent<TransformComponent>(airAlarm).LocalPosition;
            var airAlarmDeviceCount = entMan.GetComponent<DeviceListComponent>(airAlarm).Devices.Count;

            var pipe = entMan.EntityQuery<MetaDataComponent>(true)
                .Select(m => m.Owner)
                .First(uid => entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                              entMan.GetComponent<TransformComponent>(uid).Anchored &&
                              entMan.HasComponent<AtmosPipeColorComponent>(uid));
            var pipeProto = entMan.GetComponent<MetaDataComponent>(pipe).EntityPrototype!.ID;
            var pipePosition = entMan.GetComponent<TransformComponent>(pipe).LocalPosition;
            var pipeRotation = entMan.GetComponent<TransformComponent>(pipe).LocalRotation.GetDir();
            var pipeColor = entMan.GetComponent<AtmosPipeColorComponent>(pipe).Color;

            var grinder = entMan.EntityQuery<MetaDataComponent>(true)
                .Select(m => m.Owner)
                .First(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "KitchenReagentGrinder" &&
                              entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                              entMan.GetComponent<TransformComponent>(uid).Anchored);
            var grinderProto = entMan.GetComponent<MetaDataComponent>(grinder).EntityPrototype!.ID;
            var grinderPosition = entMan.GetComponent<TransformComponent>(grinder).LocalPosition;

            EntityUid FindOnGrid(EntityUid grid, string prototype, Vector2 localPosition, Direction? rotation = null) =>
                entMan.EntityQuery<MetaDataComponent>(true)
                    .Select(m => m.Owner)
                    .FirstOrDefault(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == prototype &&
                                           entMan.GetComponent<TransformComponent>(uid).GridUid == grid &&
                                           entMan.GetComponent<TransformComponent>(uid).LocalPosition == localPosition &&
                                           (rotation == null ||
                                            entMan.GetComponent<TransformComponent>(uid).LocalRotation.GetDir() == rotation.Value));

            void DestroyParts()
            {
                var targetWall = entMan.EntityQuery<MetaDataComponent>(true)
                    .Select(m => m.Owner)
                    .First(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WallShuttle" &&
                                  entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                                  entMan.GetComponent<TransformComponent>(uid).LocalPosition == wallPosition);
                entMan.DeleteEntity(targetWall);
                entMan.SpawnEntity("Girder", new EntityCoordinates(ship, wallPosition));
                var targetGrinder = FindOnGrid(ship, grinderProto, grinderPosition);
                if (targetGrinder != EntityUid.Invalid)
                {
                    entMan.DeleteEntity(targetGrinder);
                    entMan.SpawnEntity("MachineFrameDestroyed", new EntityCoordinates(ship, grinderPosition));
                }
                var targetAlarm = FindOnGrid(ship, airAlarmProto, airAlarmPosition);
                if (targetAlarm != EntityUid.Invalid)
                    entMan.DeleteEntity(targetAlarm);
                var targetPipe = FindOnGrid(ship, pipeProto, pipePosition, pipeRotation);
                if (targetPipe != EntityUid.Invalid)
                    entMan.DeleteEntity(targetPipe);
                mapSystem.SetTile(ship, shipGrid, floorTile, new Tile(plating.TileId));
                atmosphere.GetTileMixture(new Entity<TransformComponent?>(apple, null))?.Clear();
            }

            void AssertPartsRestored(EntityUid grid)
            {
                var gridComp = entMan.GetComponent<MapGridComponent>(grid);
                Assert.That(mapSystem.GetAllTiles(grid, gridComp)
                        .Any(t => t.GridIndices == floorTile && t.Tile.TypeId == originalFloor.TypeId), Is.True,
                    "destroyed floor tile must be restored from the blueprint");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true)
                        .Any(m => m.EntityPrototype?.ID == "WallShuttle" &&
                                  entMan.GetComponent<TransformComponent>(m.Owner).GridUid == grid &&
                                  entMan.GetComponent<TransformComponent>(m.Owner).Anchored &&
                                  new Vector2i((int) MathF.Floor(entMan.GetComponent<TransformComponent>(m.Owner).LocalPosition.X),
                                      (int) MathF.Floor(entMan.GetComponent<TransformComponent>(m.Owner).LocalPosition.Y)) == wallTile),
                    Is.True, "destroyed wall must be restored from the blueprint");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m =>
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == grid &&
                        (m.EntityPrototype?.ID == "Girder" || m.EntityPrototype?.ID == "GirderDiagonal" ||
                         m.EntityPrototype?.ID == "MachineFrameDestroyed")), Is.False,
                    "repair must remove girder and destroyed machine frame debris");
                Assert.That(FindOnGrid(grid, grinderProto, grinderPosition), Is.Not.EqualTo(EntityUid.Invalid),
                    "destroyed machine must be restored from the blueprint");
                var probe = entMan.SpawnEntity("FoodApple",
                    new EntityCoordinates(grid, floorTile.X + 0.5f, floorTile.Y + 0.5f));
                var air = atmosphere.GetTileMixture(new Entity<TransformComponent?>(probe, null));
                entMan.DeleteEntity(probe);
                Assert.That(air?.GetMoles(Gas.Oxygen) ?? 0f, Is.GreaterThan(0f),
                    "repair must restore breathable atmosphere");

                var restoredAlarm = FindOnGrid(grid, airAlarmProto, airAlarmPosition);
                Assert.That(restoredAlarm, Is.Not.EqualTo(EntityUid.Invalid), "destroyed air alarm must be restored");
                Assert.That(entMan.TryGetComponent<DeviceListComponent>(restoredAlarm, out var restoredList), Is.True,
                    "restored air alarm must keep its device list");
                Assert.That(restoredList!.Devices, Has.Count.EqualTo(airAlarmDeviceCount),
                    "restored air alarm must reference the same number of devices");
                Assert.That(restoredList.Devices.All(device =>
                        entMan.GetComponent<TransformComponent>(device).GridUid == grid &&
                        entMan.TryGetComponent<DeviceNetworkComponent>(device, out var network) &&
                        network.DeviceLists.Contains(restoredAlarm)), Is.True,
                    "restored air alarm device list must be wired both ways");

                var restoredPipe = FindOnGrid(grid, pipeProto, pipePosition, pipeRotation);
                Assert.That(restoredPipe, Is.Not.EqualTo(EntityUid.Invalid), "destroyed pipe must be restored");
                Assert.That(entMan.GetComponent<AtmosPipeColorComponent>(restoredPipe).Color, Is.EqualTo(pipeColor),
                    "restored pipe must keep its blueprint color");
            }

            DestroyParts();
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.True,
                "repairing a deployed shuttle must restore destroyed parts");
            AssertPartsRestored(ship);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(passenger), Is.False, "repair must keep people aboard");
                Assert.That(entMan.Deleted(apple), Is.False, "repair must keep loose items aboard");
                Assert.That(entMan.Deleted(crate), Is.False, "repair must keep cargo aboard");
                Assert.That(entMan.Deleted(puddle), Is.True, "repair must clear puddles from the ship");
                Assert.That(entMan.Deleted(trash), Is.True, "repair must clear trash from the ship");
                Assert.That(entMan.Deleted(cigarette), Is.False, "repair must keep disallowed trash items");
                Assert.That(entMan.Deleted(cash), Is.False, "repair must keep valuables aboard");
                Assert.That(entMan.GetComponent<TransformComponent>(passenger).GridUid, Is.EqualTo(ship));
                Assert.That(entMan.GetComponent<TransformComponent>(apple).GridUid, Is.EqualTo(ship));
                Assert.That(entMan.GetComponent<TransformComponent>(crate).GridUid, Is.EqualTo(ship));
            });
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.False,
                "repair must be a no-op once every destroyed part is restored");

            DestroyParts();
            var storedTrashName = prefix + "-stored-trash";
            var storedPuddleName = prefix + "-stored-puddle";
            var storedCigaretteName = prefix + "-stored-cigarette";
            var storedCashName = prefix + "-stored-cash";
            var storedTrash = entMan.SpawnEntity("TrashBananaPeel", floorCoords);
            metadata.SetEntityName(storedTrash, storedTrashName);
            Assert.That(puddleSystem.TrySpillAt(floorCoords, new Solution("Water", FixedPoint2.New(20)),
                out var storedPuddle), Is.True);
            metadata.SetEntityName(storedPuddle, storedPuddleName);
            var storedCigarette = entMan.SpawnEntity("Cigarette", floorCoords);
            metadata.SetEntityName(storedCigarette, storedCigaretteName);
            var storedCash = entMan.SpawnEntity("SpaceCash", floorCoords);
            metadata.SetEntityName(storedCash, storedCashName);

            yard.SaveShips();
            var path = new Robust.Shared.Utility.ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
            Assert.That(resources.UserData.TryReadAllText(path, out var saved), Is.True);
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(saved)), Is.GreaterThan(0),
                "missing hull parts must count towards the stored repair cost");
            Assert.Multiple(() =>
            {
                Assert.That(saved, Does.Not.Contain("bodyA: invalid"), "docking joints must not keep dangling bodies");
                Assert.That(saved, Does.Not.Contain("bodyB: invalid"), "docking joints must not keep dangling bodies");
                Assert.That(saved, Does.Not.Contain("- invalid"), "excluded references must be stripped cleanly");
                Assert.That(saved, Does.Not.Contain(storedTrashName), "loose trash must not be stored");
                Assert.That(saved, Does.Not.Contain(storedPuddleName), "puddles must not be stored");
                Assert.That(saved, Does.Not.Contain(storedCigaretteName), "loose items must not be stored");
                Assert.That(saved, Does.Not.Contain(storedCashName), "loose valuables must not be stored");
                Assert.That(saved, Does.Not.Contain(appleName), "loose cargo must not be stored");
                Assert.That(saved, Does.Not.Contain(crateName), "loose cargo must not be stored");
                Assert.That(saved, Does.Not.Contain(gpsName), "loose items must not be stored");
                Assert.That(saved, Does.Not.Contain(passengerName), "crew must not be stored");
                Assert.That(saved, Does.Not.Match(@"(?m)^- proto: (?:Girder|GirderDiagonal|MachineFrameDestroyed)\s*$"),
                    "destroyed wall and machine debris must not be stored");
            });

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            Assert.That(shop.TryRepairStoredShip(path, vesselProto), Is.True,
                "stored repair must restore destroyed hull parts");
            Assert.That(resources.UserData.TryReadAllText(path, out var repaired), Is.True);
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(repaired)), Is.Zero);
            Assert.That(repaired, Does.Not.Contain("StoredShipDamageComponent"));
            Assert.That(repaired, Does.Not.Match(@"(?m)^- proto: (?:Girder|GirderDiagonal|MachineFrameDestroyed)\s*$"),
                "stored repair must not keep destroyed wall and machine debris");
            Assert.Multiple(() =>
            {
                Assert.That(repaired, Does.Not.Contain(storedTrashName),
                    "stored repair must remove trash before saving the snapshot");
                Assert.That(repaired, Does.Not.Contain(storedPuddleName),
                    "stored repair must remove puddles before saving the snapshot");
                Assert.That(repaired, Does.Not.Contain(storedCigaretteName),
                    "stored repair must strip loose items from the snapshot");
                Assert.That(repaired, Does.Not.Contain(storedCashName),
                    "stored repair must strip loose valuables from the snapshot");
                Assert.That(repaired, Does.Not.Contain(appleName),
                    "stored repair must strip loose cargo from the snapshot");
                Assert.That(repaired, Does.Not.Contain(crateName),
                    "stored repair must strip loose containers from the snapshot");
                Assert.That(repaired, Does.Not.Contain(gpsName),
                    "stored repair must strip loose tools from the snapshot");
                Assert.That(repaired, Does.Not.Contain(passengerName),
                    "stored repair must strip crew from the snapshot");
            });

            Order(recall: true);
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            AssertPartsRestored(restored);
            Assert.Multiple(() =>
            {
                var restoredName = entMan.GetComponent<MetaDataComponent>(restored).EntityName;
                Assert.That(restoredName, Does.StartWith(shipName + " "),
                    "recall must keep the saved ship name");
                Assert.That(restoredName, Does.Match(@".*\s\d{3}$"),
                    "a recalled ship must get a fresh hull number");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == appleName ||
                        m.EntityName == crateName ||
                        m.EntityName == gpsName ||
                        m.EntityName == storedCigaretteName ||
                        m.EntityName == storedCashName ||
                        m.EntityName == storedTrashName ||
                        m.EntityName == storedPuddleName ||
                        m.EntityName == passengerName), Is.False,
                    "loose items, cargo, trash, puddles and crew must not be restored from the snapshot");
            });

            var directory = new Robust.Shared.Utility.ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RepairedTurretKeepsArmamentTier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            const string vessel = "TestShipyardTurretVessel";
            const int price = 1000;
            var yard = server.System<ShipyardSystem>();
            var turretTiers = server.System<ShuttleTurretTierSystem>();
            var vesselProto = prototypes.Index<VesselPrototype>(vessel);
            var buyer = Guid.NewGuid();
            var credits = 10_000;

            void Pay(int cost, Func<bool> deliver)
            {
                if (credits < cost)
                    return;
                credits -= cost;
                if (!deliver())
                    credits += cost;
            }

            var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            consoleComp.NextPurchaseTime = TimeSpan.Zero;
            yard.Order((console, consoleComp), actor, buyer,
                new ShipyardConsolePurchaseMessage(vessel) { Actor = actor }, () => true, Pay);
            Assert.That(credits, Is.EqualTo(10_000 - price));
            var home = map.Grid.Owner;
            var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);

            List<EntityUid> AnchoredTurrets()
            {
                var result = new List<EntityUid>();
                var query = entMan.EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
                while (query.MoveNext(out var uid, out _, out var xform))
                {
                    if (xform.GridUid == ship && xform.Anchored)
                        result.Add(uid);
                }
                return result;
            }

            var initial = AnchoredTurrets();
            Assert.That(initial.Count, Is.GreaterThanOrEqualTo(2), "test shuttle must start with at least two turrets");
            Assert.That(turretTiers.UpgradeGrid(ship, 2), Is.EqualTo(initial.Count), "all turrets must upgrade together");
            entMan.EnsureComponent<ShipyardArmamentTierComponent>(ship).Tier = 2;

            // Restoring one destroyed turret must keep the ship's current Mk II armament.
            entMan.DeleteEntity(initial[0]);
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.True, "repair must restore a destroyed turret");
            var afterOne = AnchoredTurrets();
            Assert.That(afterOne, Has.Count.EqualTo(initial.Count), "the destroyed turret must be restored");
            Assert.That(afterOne.All(uid =>
                    entMan.TryGetComponent<ShuttleTurretTierComponent>(uid, out var tier) && tier.Tier == 2), Is.True,
                "the restored turret must keep the Mk II armament tier");

            // Even when every turret is destroyed, the grid armament upgrade must survive repair.
            foreach (var turret in afterOne)
                entMan.DeleteEntity(turret);
            Assert.That(yard.TryRepairDeployed(ship, vesselProto), Is.True, "repair must restore all destroyed turrets");
            var afterAll = AnchoredTurrets();
            Assert.That(afterAll, Has.Count.EqualTo(initial.Count), "all destroyed turrets must be restored");
            Assert.That(afterAll.All(uid =>
                    entMan.TryGetComponent<ShuttleTurretTierComponent>(uid, out var tier) && tier.Tier == 2), Is.True,
                "restored turrets must keep the grid armament tier");

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
            var directory = new Robust.Shared.Utility.ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }

    private static Robust.Shared.Serialization.Markdown.Mapping.MappingDataNode Parse(string text)
    {
        using var reader = new System.IO.StringReader(text);
        return (Robust.Shared.Serialization.Markdown.Mapping.MappingDataNode)
            Robust.Shared.Serialization.Markdown.DataNodeParser.ParseYamlStream(reader).First().Root;
    }
}
