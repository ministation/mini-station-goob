// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Piping.Components;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Fluids.EntitySystems;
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
using Content.Shared.Station.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class RealShipyardRepairTest
{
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
            metadata.SetEntityName(marker, uniqueName);
            mapSystem.SetTile(ship, shipGrid, change, new Tile(tileDef.TileId, 1));
            var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
            metadata.SetEntityName(wall, uniqueName + "-wall");
            var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");
            server.System<DamageableSystem>().TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
            Assert.That(entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.Positive);

            yard.SaveShips();
            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            var stored = yard.GetStoredShipFiles(buyer);
            Assert.That(stored, Has.Count.EqualTo(1), "the bought vessel must be stored in the hangar");
            var path = stored[0].Path;
            Assert.That(resources.UserData.TryReadAllText(path, out var beforeRepair), Is.True);
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(beforeRepair)), Is.GreaterThan(0), "the saved ship must remember its damage");

            Assert.That(shop.TryRepairStoredShip(path), Is.True);
            Assert.That(resources.UserData.TryReadAllText(path, out var afterRepair), Is.True);
            Assert.That(afterRepair, Does.Not.Contain("StoredShipDamageComponent"));
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(afterRepair)), Is.Zero);

            Order(vessel, recall: true);
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            var restoredWall = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == uniqueName + "-wall");
            Assert.That(entMan.GetComponent<DamageableComponent>(restoredWall.Owner).TotalDamage.Float(), Is.Zero,
                "a repaired vessel must be recalled without its saved damage");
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
            var pipeColor = entMan.GetComponent<AtmosPipeColorComponent>(pipe).Color;

            EntityUid FindOnGrid(EntityUid grid, string prototype, Vector2 localPosition) =>
                entMan.EntityQuery<MetaDataComponent>(true)
                    .Select(m => m.Owner)
                    .FirstOrDefault(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == prototype &&
                                           entMan.GetComponent<TransformComponent>(uid).GridUid == grid &&
                                           entMan.GetComponent<TransformComponent>(uid).LocalPosition == localPosition);

            void DestroyParts()
            {
                var targetWall = entMan.EntityQuery<MetaDataComponent>(true)
                    .Select(m => m.Owner)
                    .First(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WallShuttle" &&
                                  entMan.GetComponent<TransformComponent>(uid).GridUid == ship &&
                                  entMan.GetComponent<TransformComponent>(uid).LocalPosition == wallPosition);
                entMan.DeleteEntity(targetWall);
                var targetAlarm = FindOnGrid(ship, airAlarmProto, airAlarmPosition);
                if (targetAlarm != EntityUid.Invalid)
                    entMan.DeleteEntity(targetAlarm);
                var targetPipe = FindOnGrid(ship, pipeProto, pipePosition);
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

                var restoredPipe = FindOnGrid(grid, pipeProto, pipePosition);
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
                Assert.That(saved, Does.Contain(storedTrashName), "the stored snapshot must contain the test trash");
                Assert.That(saved, Does.Contain(storedPuddleName), "the stored snapshot must contain the test puddle");
            });

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            Assert.That(shop.TryRepairStoredShip(path, vesselProto), Is.True,
                "stored repair must restore destroyed hull parts");
            Assert.That(resources.UserData.TryReadAllText(path, out var repaired), Is.True);
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(repaired)), Is.Zero);
            Assert.That(repaired, Does.Not.Contain("StoredShipDamageComponent"));
            Assert.Multiple(() =>
            {
                Assert.That(repaired, Does.Not.Contain(storedTrashName),
                    "stored repair must remove trash before saving the snapshot");
                Assert.That(repaired, Does.Not.Contain(storedPuddleName),
                    "stored repair must remove puddles before saving the snapshot");
                Assert.That(repaired, Does.Contain(storedCigaretteName),
                    "stored repair must keep disallowed trash items");
                Assert.That(repaired, Does.Contain(storedCashName), "stored repair must keep valuables");
            });

            Order(recall: true);
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            AssertPartsRestored(restored);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(restored).EntityName, Is.EqualTo(shipName),
                    "recall must keep the saved ship name");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == appleName &&
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True,
                    "stored cargo must survive repair");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == crateName &&
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True,
                    "stored crate must survive repair");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == gpsName &&
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True,
                    "a GPS with runtime UI entries must save and survive repair");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == storedCigaretteName &&
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True,
                    "a stored disallowed trash item must survive repair");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == storedCashName &&
                        entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored), Is.True,
                    "a stored valuable item must survive repair");
                Assert.That(entMan.EntityQuery<MetaDataComponent>(true).Any(m => m.EntityName == storedTrashName ||
                        m.EntityName == storedPuddleName), Is.False,
                    "stored trash and puddles must not come back after repair");
            });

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
