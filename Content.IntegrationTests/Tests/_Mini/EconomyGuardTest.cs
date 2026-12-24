// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Xenobiology.Components;
using Content.Server.Botany;
using Content.Server.Botany.Components;
using Content.Server.Botany.Systems;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Power.Components;
using Content.Server.Station.Systems;
using Content.Shared.ADT.SeedDna;
using Content.Shared.ADT.SeedDna.Components;
using Content.Shared.Atmos;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Research.Prototypes;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Regression guards for the economy audit: gas, vending, xenobiology and botany sale values.
/// </summary>
[TestFixture]
public sealed class EconomyGuardTest
{
    [Test]
    public async Task PalletSaleRejectsVendedAndBlacklistedItems()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var pricing = server.System<PricingSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid console = default;
        EntityUid actor = default;
        EntityUid canister = default;
        EntityUid vendedApple = default;
        EntityUid telecrystal = default;
        EntityUid adamantineBar = default;
        EntityUid normalApple = default;
        var expectedCash = 0;
        var canisterPrice = 0.0;

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x <= 4; x++)
            {
                for (var y = 0; y <= 3; y++)
                    mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            var station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationBankAccountComponent>(station);
            stationSystem.AddGridToStation(station, grid.Owner);
            entMan.EnsureComponent<TradeStationComponent>(grid.Owner);

            var pallet = entMan.SpawnEntity("CargoPalletSell", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            transform.AnchorEntity(pallet);

            console = entMan.SpawnEntity("ComputerPalletConsole", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 1.5f)));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid.Owner, new Vector2(3.5f, 1.5f)));

            canister = entMan.SpawnEntity("FrezonCanister", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            vendedApple = entMan.SpawnEntity("FoodApple", new EntityCoordinates(grid.Owner, new Vector2(1.6f, 1.5f)));
            entMan.EnsureComponent<VendedItemComponent>(vendedApple);
            telecrystal = entMan.SpawnEntity("Telecrystal1", new EntityCoordinates(grid.Owner, new Vector2(1.4f, 1.5f)));
            adamantineBar = entMan.SpawnEntity("XenobioAdamantineBar", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.6f)));
            normalApple = entMan.SpawnEntity("FoodApple", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.4f)));

            canisterPrice = pricing.GetPrice(canister);
            expectedCash = (int) Math.Round(canisterPrice + pricing.GetPrice(normalApple));
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(canisterPrice, Is.GreaterThan(5000), "Old gas prices must be restored for appraisal.");
                Assert.That(expectedCash, Is.GreaterThan(0), "A normal apple must have a sell value.");
            });

            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = actor });

            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(canister), Is.True, "Gas canisters must be sellable in cargo again.");
                Assert.That(entMan.Deleted(vendedApple), Is.False, "Vended items must not be sold to cargo.");
                Assert.That(entMan.Deleted(telecrystal), Is.False, "Blacklisted telecrystals must not be sold to cargo.");
                Assert.That(entMan.Deleted(adamantineBar), Is.False, "Blacklisted adamantine bars must not be sold to cargo.");
                Assert.That(entMan.Deleted(normalApple), Is.True, "Regular items must still be sold.");
                Assert.That(GetCash(entMan), Is.EqualTo(expectedCash), "Gas canister and regular apple must be paid out.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GatfruitRevolverSaleAndSeedFarmingAreBlocked()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var botany = server.System<BotanySystem>();
        var cargo = server.System<CargoSystem>();
        var pricing = server.System<PricingSystem>();
        var itemSlots = server.System<ItemSlotsSystem>();

        EntityUid actor = default;
        EntityUid python = default;
        EntityUid pythonAp = default;
        EntityUid inspector = default;
        EntityUid extractor = default;
        EntityUid grownProduce = default;
        EntityUid wheatProduce = default;
        EntityUid dnaConsole = default;
        EntityUid seedPacket = default;
        EntityUid tray = default;
        EntityUid clippers = default;
        var pythonPrice = 0.0;

        await server.WaitPost(() =>
        {
            var coords = map.GridCoords;
            actor = entMan.SpawnEntity("MobHuman", coords);
            python = entMan.SpawnEntity("WeaponRevolverPython", coords);
            pythonAp = entMan.SpawnEntity("WeaponRevolverPythonAP", coords);
            inspector = entMan.SpawnEntity("WeaponRevolverInspector", coords);
            pythonPrice = pricing.GetPrice(python);

            extractor = entMan.SpawnEntity("SeedExtractor", coords);
            entMan.RemoveComponent<ApcPowerReceiverComponent>(extractor);

            var gatfruitSeed = protoMan.Index<SeedPrototype>("gatfruit");
            grownProduce = botany.GenerateProduct(gatfruitSeed, coords).First();
            wheatProduce = entMan.SpawnEntity("WheatBushel", coords);

            dnaConsole = entMan.SpawnEntity("ADTComputerBotanicalSeedDNAManipulator", coords);
            seedPacket = botany.SpawnSeedPacket(gatfruitSeed, coords, dnaConsole);
            Assert.That(itemSlots.TryInsert(dnaConsole, SeedDnaConsoleComponent.SeedSlotId, seedPacket, null), Is.True);

            tray = entMan.SpawnEntity("hydroponicsTray", coords);
            clippers = entMan.SpawnEntity("HydroponicsToolClippers", coords);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(pythonPrice, Is.GreaterThan(0), "Revolver keeps its appraisal value.");
                Assert.That(cargo.CanSellOnPallet(python), Is.False, "Python must not be sellable to cargo.");
                Assert.That(cargo.CanSellOnPallet(pythonAp), Is.False, "Armor-piercing Python must not be sellable either.");
                Assert.That(cargo.CanSellOnPallet(inspector), Is.True, "Other revolvers must still be sellable.");
            });

            var extractorCoords = entMan.GetComponent<TransformComponent>(extractor).Coordinates;

            // Harvested gatfruit cannot be converted into seeds.
            entMan.EventBus.RaiseLocalEvent(extractor,
                new InteractUsingEvent(actor, grownProduce, extractor, extractorCoords));
            Assert.That(entMan.IsQueuedForDeletion(grownProduce), Is.False,
                "Gatfruit must not be consumed by the seed extractor.");

            // Other plants must still be extractable.
            entMan.EventBus.RaiseLocalEvent(extractor,
                new InteractUsingEvent(actor, wheatProduce, extractor, extractorCoords));
            Assert.That(entMan.IsQueuedForDeletion(wheatProduce), Is.True,
                "Regular produce must still be accepted by the seed extractor.");

            // Clearing Seedless through the DNA console must not unlock seed farming.
            entMan.EventBus.RaiseLocalEvent(dnaConsole,
                new WriteToTargetSeedDataMessage(TargetSeedData.Seed, new SeedDataDto { Seedless = false }));
            var editedSeed = entMan.GetComponent<SeedComponent>(seedPacket).Seed;
            Assert.That(editedSeed, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(editedSeed!.Seedless, Is.False);
                Assert.That(editedSeed.SeedExtractable, Is.False, "DNA console must not unlock seed extraction.");
            });

            var bypassProduce = botany.GenerateProduct(editedSeed, extractorCoords).First();
            entMan.EventBus.RaiseLocalEvent(extractor,
                new InteractUsingEvent(actor, bypassProduce, extractor, extractorCoords));
            Assert.That(entMan.IsQueuedForDeletion(bypassProduce), Is.False,
                "DNA-edited gatfruit must still refuse seed extraction.");

            // Sampling a gatfruit plant must not spawn a seed packet.
            var trayComp = entMan.GetComponent<PlantHolderComponent>(tray);
            trayComp.Seed = editedSeed;
            trayComp.Age = 100;
            trayComp.Health = 100;
            trayComp.Dead = false;
            trayComp.Sampled = false;
            var trayCoords = entMan.GetComponent<TransformComponent>(tray).Coordinates;
            var seedPacketsBefore = CountSeedEntities(entMan);
            entMan.EventBus.RaiseLocalEvent(tray,
                new InteractUsingEvent(actor, clippers, tray, trayCoords));
            Assert.Multiple(() =>
            {
                Assert.That(trayComp.Sampled, Is.False, "Gatfruit plant must not be sampled for seeds.");
                Assert.That(CountSeedEntities(entMan), Is.EqualTo(seedPacketsBefore),
                    "Sampling must not spawn a seed packet.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BotanyAndXenobiologySaleValuesAndRecipesAreSane()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var pricing = server.System<PricingSystem>();

        await server.WaitPost(() =>
        {
            var seed = entMan.SpawnEntity("WheatSeeds", map.GridCoords);
            var nutrislime = entMan.SpawnEntity("Nutrislime", map.GridCoords);
            var bar = entMan.SpawnEntity("XenobioAdamantineBar", map.GridCoords);

            Assert.Multiple(() =>
            {
                Assert.That(pricing.GetPrice(seed), Is.EqualTo(0), "Seed packets must have no resale value.");
                Assert.That(pricing.GetPrice(nutrislime), Is.EqualTo(30).Within(0.01), "Nutrislime must not be a money printer.");
                Assert.That(pricing.GetPrice(bar), Is.EqualTo(1000).Within(0.01), "Adamantine bar value must be sane.");
                Assert.That(protoMan.Index<LatheRecipePrototype>("PowerCageSmall").Result?.Id, Is.EqualTo("PowerCageSmallEmpty"));
                Assert.That(protoMan.Index<LatheRecipePrototype>("PowerCageMedium").Result?.Id, Is.EqualTo("PowerCageMediumEmpty"));
                Assert.That(protoMan.Index<LatheRecipePrototype>("PowerCageHigh").Result?.Id, Is.EqualTo("PowerCageHighEmpty"));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SeedDnaConsoleSanitizesForgedClientData()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var itemSlots = server.System<ItemSlotsSystem>();

        EntityUid console = default;
        EntityUid seed = default;

        await server.WaitPost(() =>
        {
            console = entMan.SpawnEntity("ADTComputerBotanicalSeedDNAManipulator", map.GridCoords);
            seed = server.System<BotanySystem>().SpawnSeedPacket(
                protoMan.Index<SeedPrototype>("wheat"), map.GridCoords, console);
            Assert.That(itemSlots.TryInsert(console, SeedDnaConsoleComponent.SeedSlotId, seed, null), Is.True);
        });

        await server.WaitAssertion(() =>
        {
            var forged = new SeedDataDto
            {
                ExudeGasses = new Dictionary<Gas, float> { { Gas.Frezon, 0.5f }, { Gas.Tritium, 0.5f } },
                ConsumeGasses = new Dictionary<Gas, float> { { Gas.AntiNoblium, 0.5f } },
                Yield = 1000,
                Potency = 1000,
                Endurance = 99999f,
                Chemicals = new Dictionary<string, SeedChemQuantityDto>
                {
                    ["Nutriment"] = new SeedChemQuantityDto { Min = 100, Max = 100, PotencyDivisor = 1 },
                    ["Nutrislime"] = new SeedChemQuantityDto { Min = 100, Max = 100, PotencyDivisor = 1 },
                },
            };

            entMan.EventBus.RaiseLocalEvent(console, new WriteToTargetSeedDataMessage(TargetSeedData.Seed, forged));

            var data = entMan.GetComponent<SeedComponent>(seed).Seed!;
            Assert.Multiple(() =>
            {
                Assert.That(data.Yield, Is.LessThanOrEqualTo(10));
                Assert.That(data.Potency, Is.LessThanOrEqualTo(100));
                Assert.That(data.Endurance, Is.LessThanOrEqualTo(500));
                Assert.That(data.Chemicals.ContainsKey("Nutrislime"), Is.False, "Forged chemicals must not be accepted.");
                Assert.That(data.Chemicals.ContainsKey("Nutriment"), Is.True);
                Assert.That(data.Chemicals.Values.Sum(c => c.Max.Float()), Is.LessThanOrEqualTo(100.01f));
                Assert.That(data.Chemicals.Values.All(c => c.Max.Float() <= 25.01f), Is.True);
                Assert.That(data.ExudeGasses.ContainsKey(Gas.Frezon), Is.False);
                Assert.That(data.ExudeGasses.ContainsKey(Gas.Tritium), Is.False);
                Assert.That(data.ConsumeGasses.ContainsKey(Gas.AntiNoblium), Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task XenobioSlimeExtractYieldIsSingle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();

        EntityUid slime = default;
        await server.WaitPost(() =>
        {
            slime = entMan.SpawnEntity("MobSlimeXenobioBaby", map.GridCoords);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<SlimeComponent>(slime).ExtractsProduced, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    private static int GetCash(IEntityManager entMan)
    {
        return entMan.EntityQuery<StackComponent>()
            .Where(stack => entMan.GetComponent<MetaDataComponent>(stack.Owner).EntityPrototype?.ID == "SpaceCash")
            .Sum(stack => stack.Count);
    }

    private static int CountSeedEntities(IEntityManager entMan)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<SeedComponent>();
        while (query.MoveNext(out _, out _))
            count++;
        return count;
    }
}
