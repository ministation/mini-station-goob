// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.ShipyardShop;
using Content.Server._Mini.TypanWar;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Access.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.ContentPack;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

/// <summary>
/// Round-end ship saves must store a clean vessel blueprint with upgrades only: items, damage,
/// mobs and custom names are dropped, while shield and engine upgrades survive recall.
/// </summary>
[TestFixture]
public sealed class ShipyardPersistenceTest
{
    [Test]
    public async Task CleanShuttleWithoutItemsOrDamageRecallsWithUpgrades()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var metadata = server.System<MetaDataSystem>();
        var damageable = server.System<DamageableSystem>();
        var blunt = prototypes.Index<DamageTypePrototype>("Blunt");
        var (station, console, actor) = await SetupStation(pair, map);

        await server.WaitAssertion(() =>
        {
            const string vessel = "Garden";
            const int price = 38_000;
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
            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
            var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);

            // Everything players leave on the ship must be discarded between rounds.
            var uniqueName = Guid.NewGuid().ToString();
            metadata.SetEntityName(ship, uniqueName);
            var marker = entMan.SpawnEntity("FoodApple", tileCentre);
            metadata.SetEntityName(marker, "persist-item");
            var wall = entMan.SpawnEntity("WallShuttle", tileCentre);
            metadata.SetEntityName(wall, "persist-wall");
            damageable.TryChangeDamage(wall, new DamageSpecifier(blunt, 5), true);
            for (var i = 0; i < 2; i++)
            {
                var mob = entMan.SpawnEntity("MobMouse", tileCentre);
                metadata.SetEntityName(mob, $"persist-mob-{i}");
                damageable.TryChangeDamage(mob, new DamageSpecifier(blunt, 10), true);
            }

            // Only improvements survive: shield tier for the small hull and tier 2 engines.
            entMan.EnsureComponent<SectorDeflectorComponent>(ship).ShuttleTier = 1;
            entMan.EnsureComponent<ShipyardDriveComponent>(ship).Tier = 2;

            yard.SaveShips();

            var path = new ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
            Assert.That(resources.UserData.Exists(path), Is.True, "the purchased ship must be saved");
            Assert.That(resources.UserData.TryReadAllText(path, out var saved), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(saved, Does.Not.Contain("persist-item"), "loose items must not be saved");
                Assert.That(saved, Does.Not.Contain("persist-wall"), "added walls must not be saved");
                Assert.That(saved, Does.Not.Contain("persist-mob-"), "mobs must not be saved");
                Assert.That(saved, Does.Not.Contain("StoredShipDamage"), "damage snapshots are no longer stored");
            });
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(saved)), Is.Zero,
                "a clean snapshot must not report saved damage or missing parts");

            var vesselProto = prototypes.Index<VesselPrototype>(vessel);
            var quoted = ShipyardShopSystem.Quote(Parse(saved), vesselProto.Category);
            Assert.Multiple(() =>
            {
                Assert.That(quoted.ShieldTier, Is.EqualTo(1), "the saved shield upgrade must be quoted");
                Assert.That(quoted.ShieldCost, Is.Zero, "an installed shield must not be offered again");
                Assert.That(quoted.EngineTier, Is.EqualTo(2), "the saved engine upgrade must be quoted");
                Assert.That(quoted.EngineCount, Is.GreaterThan(0));
            });

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            Order(vessel, recall: true);
            Assert.That(mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Count(g => g != home), Is.EqualTo(1),
                "the purchased ship must be recallable in the next round");
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m =>
                        m.EntityName is "persist-item" or "persist-wall" or "persist-mob-0" or "persist-mob-1"),
                    Is.False, "items, damaged walls and mobs must not be restored");
                Assert.That(entMan.GetComponent<MetaDataComponent>(restored).EntityName, Is.Not.EqualTo(uniqueName),
                    "a custom ship name must not survive recall");
                Assert.That(entMan.HasComponent<StoredShipDamageComponent>(restored), Is.False,
                    "a clean recall must not carry a damage snapshot");
                Assert.That(entMan.GetComponent<SectorDeflectorComponent>(restored).ShuttleTier, Is.EqualTo(1),
                    "the shield upgrade must be applied on recall");
                Assert.That(entMan.GetComponent<ShipyardDriveComponent>(restored).Tier, Is.EqualTo(2),
                    "the engine upgrade must be applied on recall");
            });

            var directory = new ResPath($"/Shipyard/{buyer:N}");
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LegacySnapshotWithItemsRecallsCleanShuttleWithUpgrades()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var resources = server.ResolveDependency<IResourceManager>();
        var metadata = server.System<MetaDataSystem>();
        var loader = server.System<MapLoaderSystem>();
        var (station, console, actor) = await SetupStation(pair, map);

        await server.WaitAssertion(() =>
        {
            const string vessel = "Garden";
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
            var home = map.Grid.Owner;
            var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
            var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
            var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);

            var item = entMan.SpawnEntity("ClothingBackpackSatchelLeather", tileCentre);
            metadata.SetEntityName(item, "legacy-item");
            entMan.EnsureComponent<SectorDeflectorComponent>(ship).ShuttleTier = 1;
            entMan.EnsureComponent<ShipyardDriveComponent>(ship).Tier = 2;

            // Simulate a snapshot written by the old round-end code: the whole live grid with items.
            using var writer = new StringWriter();
            Assert.That(loader.TrySaveGrid(ship, writer, new SerializationOptions
                    { MissingEntityBehaviour = MissingEntityBehaviour.Ignore }), Is.True,
                "the legacy live-grid snapshot must serialize");
            var legacy = writer.ToString();
            Assert.That(legacy, Does.Contain("legacy-item"), "the legacy snapshot must contain the player item");

            var directory = new ResPath($"/Shipyard/{buyer:N}");
            var path = new ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
            resources.UserData.CreateDir(directory);
            using (var file = resources.UserData.OpenWriteText(path))
                file.Write(legacy);

            entMan.DeleteEntity(ship);
            yard.OnRoundRestart(new RoundRestartCleanupEvent());

            Order(vessel, recall: true);
            var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == "legacy-item"),
                    Is.False, "items from a legacy snapshot must not be restored");
                Assert.That(entMan.GetComponent<SectorDeflectorComponent>(restored).ShuttleTier, Is.EqualTo(1),
                    "upgrades from a legacy snapshot must still apply");
                Assert.That(entMan.GetComponent<ShipyardDriveComponent>(restored).Tier, Is.EqualTo(2),
                    "engine upgrades from a legacy snapshot must still apply");
            });

            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid Console, EntityUid Actor)> SetupStation(
        TestPair pair, TestMapData map)
    {
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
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
        return (station, console, actor);
    }

    private static MappingDataNode Parse(string text)
    {
        using var reader = new StringReader(text);
        return (MappingDataNode) DataNodeParser.ParseYamlStream(reader).First().Root;
    }
}
