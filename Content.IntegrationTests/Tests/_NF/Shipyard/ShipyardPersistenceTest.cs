// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Fluids.EntitySystems;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class ShipyardPersistenceTest
{
    [Test]
    public async Task DamagedShipWithUnsaveableMobsSavesAndRecalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDefs = server.ResolveDependency<ITileDefinitionManager>();
        var tileDef = tileDefs["Plating"];
        var resources = server.ResolveDependency<IResourceManager>();
        var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");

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
            var numberedName = entMan.GetComponent<MetaDataComponent>(ship).EntityName;
            Assert.That(numberedName, Does.Match(@".*\s\d{3}$"),
                "a purchased shuttle must get a three-digit hull number");
            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
            var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);

            var metadata = server.System<MetaDataSystem>();
            var damageable = server.System<DamageableSystem>();
            var containerSys = entMan.System<SharedContainerSystem>();
            var transform = entMan.System<SharedTransformSystem>();
            var puddleSystem = server.System<PuddleSystem>();
            var expectedDamage = 0.0;

            // A turret upgraded while stored only has the tier component in YAML.
            // Recall must re-apply its tier projectile and visuals.
            var turretTiers = server.System<ShuttleTurretTierSystem>();
            var turret = entMan.SpawnEntity("MiniShuttleMachineGun", tileCentre);
            transform.AnchorEntity(turret);
            metadata.SetEntityName(turret, "persist-turret");
            turretTiers.SetTurretTier(turret, 2);
            entMan.GetComponent<BasicEntityAmmoProviderComponent>(turret).Proto = "BulletShuttleMachineGun";
            // A depleted turret saved in the shipyard must come back fully loaded.
            entMan.GetComponent<BasicEntityAmmoProviderComponent>(turret).Count = 10;

            // Two saveable damaged walls must be restored after recall.
            for (var i = 0; i < 2; i++)
            {
                var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
                metadata.SetEntityName(wall, $"persist-wall-{i}");
                damageable.TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
                expectedDamage += entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float();
            }

            // Save:false mobs are omitted by the map serializer. Two damaged mobs used to make the
            // snapshot contain duplicate "invalid" entity keys and abort the whole grid save.
            for (var i = 0; i < 2; i++)
            {
                var mob = entMan.SpawnEntity("MobMouse", tileCentre);
                metadata.SetEntityName(mob, $"persist-mob-{i}");
                damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 10), true);
                Assert.That(entMan.GetComponent<DamageableComponent>(mob).TotalDamage.Float(), Is.GreaterThan(0));
            }

            // Loose items, cargo and puddles must not persist; an anchored container persists but its
            // contents are stripped so no Storage/ContainerContainer keys point at excluded entities.
            var looseApple = entMan.SpawnEntity("FoodApple", tileCentre);
            metadata.SetEntityName(looseApple, "persist-apple");
            var looseCash = entMan.SpawnEntity("SpaceCash", tileCentre);
            metadata.SetEntityName(looseCash, "persist-cash");
            var cargoBox = entMan.SpawnEntity("BoxCardboard", tileCentre);
            metadata.SetEntityName(cargoBox, "persist-box");
            transform.AnchorEntity(cargoBox);
            Assert.That(containerSys.TryGetContainer(cargoBox, StorageComponent.ContainerId, out var boxContainer), Is.True);
            var boxApple = entMan.SpawnEntity("FoodApple", tileCentre);
            metadata.SetEntityName(boxApple, "persist-box-apple");
            Assert.That(containerSys.Insert(boxApple, boxContainer!), Is.True);
            var floorTile = mapSystem.GetAllTiles(ship, shipGrid)
                .First(t => tileDefs[t.Tile.TypeId].ID.StartsWith("Floor", StringComparison.Ordinal)).GridIndices;
            var floorCoords = new EntityCoordinates(ship, floorTile.X + 0.5f, floorTile.Y + 0.5f);
            Assert.That(puddleSystem.TrySpillAt(floorCoords, new Solution("Water", FixedPoint2.New(20)), out var puddle), Is.True);
            metadata.SetEntityName(puddle, "persist-puddle");

            yard.SaveShips();

            // GetStoredShipFiles hides deployed ships, so check the snapshot file directly.
            var path = new ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
            Assert.That(resources.UserData.Exists(path), Is.True,
                "the purchased ship must be saved even with damaged save:false mobs aboard");
            Assert.That(resources.UserData.TryReadAllText(path, out var saved), Is.True);
            Assert.That(saved, Does.Not.Contain(numberedName),
                "the hull number must not be written to the stored shuttle");
            Assert.That(entMan.GetComponent<MetaDataComponent>(ship).EntityName, Is.EqualTo(numberedName),
                "the shuttle keeps its hull number while deployed");
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(saved)), Is.EqualTo(expectedDamage).Within(0.001),
                "only damage of serializable entities may be stored");
            Assert.Multiple(() =>
            {
                Assert.That(saved, Does.Contain("persist-wall-"), "anchored damageable structures must be saved");
                Assert.That(saved, Does.Contain("persist-box"), "anchored containers must be saved");
                Assert.That(saved, Does.Not.Contain("persist-apple"), "loose items must not persist");
                Assert.That(saved, Does.Not.Contain("persist-cash"), "loose cargo must not persist");
                Assert.That(saved, Does.Not.Contain("persist-box-apple"), "container contents must not persist");
                Assert.That(saved, Does.Not.Contain("persist-puddle"), "puddles must not persist");
                Assert.That(saved, Does.Not.Contain("persist-mob-"), "crew and save:false mobs must not persist");
                Assert.That(saved, Does.Not.Contain("- invalid"), "excluded references must be stripped cleanly");
            });

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            Order(vessel, recall: true);
            Assert.That(mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Count(g => g != home), Is.EqualTo(1),
                "the purchased ship must be recallable in the next round");
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            var restoredName = entMan.GetComponent<MetaDataComponent>(restored).EntityName;
            Assert.That(restoredName, Does.Match(@".*\s\d{3}$"),
                "a recalled shuttle must get a fresh three-digit hull number");
            Assert.That(restoredName, Is.Not.EqualTo(numberedName),
                "loading a stored shuttle must not restore its previous hull number");
            var restoredWalls = entMan.EntityQuery<MetaDataComponent>()
                .Where(m => m.EntityName.StartsWith("persist-wall-") &&
                            entMan.GetComponent<TransformComponent>(m.Owner).GridUid == restored)
                .Select(m => m.Owner)
                .ToList();
            Assert.That(restoredWalls, Has.Count.EqualTo(2), "damaged walls must be restored");
            foreach (var wall in restoredWalls)
                Assert.That(entMan.GetComponent<DamageableComponent>(wall).TotalDamage.Float(), Is.EqualTo(5).Within(0.001));

            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName.StartsWith("persist-mob-")), Is.False,
                "save:false mobs must not be part of the saved ship");
            Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m =>
                    m.EntityName.StartsWith("persist-apple") ||
                    m.EntityName.StartsWith("persist-cash") ||
                    m.EntityName.StartsWith("persist-box-apple") ||
                    m.EntityName.StartsWith("persist-puddle")), Is.False,
                "loose items, container contents and puddles must not come back after recall");
            var restoredBox = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == "persist-box").Owner;
            Assert.That(entMan.GetComponent<TransformComponent>(restoredBox).GridUid, Is.EqualTo(restored));
            Assert.That(entMan.GetComponent<StorageComponent>(restoredBox).StoredItems, Is.Empty,
                "restored containers must not keep references to excluded contents");

            var restoredTurret = entMan.EntityQuery<MetaDataComponent>().Single(m => m.EntityName == "persist-turret").Owner;
            var restoredAppearance = server.System<SharedAppearanceSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ShuttleTurretTierComponent>(restoredTurret).Tier, Is.EqualTo(2));
                Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(restoredTurret).Proto?.Id,
                    Is.EqualTo("BulletShuttleMachineGunMk2"), "recall must restore the tier projectile");
                var restoredAmmo = entMan.GetComponent<BasicEntityAmmoProviderComponent>(restoredTurret);
                Assert.That(restoredAmmo.Count, Is.EqualTo(restoredAmmo.Capacity),
                    "recall must refill turret ammo to capacity");
                Assert.That(restoredAppearance.TryGetData<int>(restoredTurret, ShuttleTurretTierVisuals.Tier, out var restoredTier),
                    Is.True, "recall must restore the tier appearance");
                Assert.That(restoredTier, Is.EqualTo(2));
            });
            var recalledGun = entMan.GetComponent<GunComponent>(restoredTurret);
            Assert.Multiple(() =>
            {
                Assert.That(recalledGun.FireRateModified, Is.GreaterThan(0f),
                    "recalled turret must get its fire rate modifiers");
                Assert.That(recalledGun.ProjectileSpeedModified, Is.GreaterThan(0f),
                    "recalled turret must get its projectile speed modifiers");
            });

            var directory = new ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static MappingDataNode Parse(string text)
    {
        using var reader = new StringReader(text);
        return (MappingDataNode) DataNodeParser.ParseYamlStream(reader).First().Root;
    }
}
