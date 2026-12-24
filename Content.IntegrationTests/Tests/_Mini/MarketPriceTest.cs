// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Stack;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Regression guards for the periodic cargo market swings.
/// </summary>
[TestFixture]
public sealed class MarketPriceTest
{
    [Test]
    public async Task CategoryClassificationAndModifiers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var pricing = server.System<PricingSystem>();
        var market = server.System<MarketPriceSystem>();

        EntityUid ore = default;
        EntityUid apple = default;
        EntityUid bar = default;
        EntityUid canister = default;
        EntityUid plain = default;
        EntityUid purchasedApple = default;
        EntityUid purchasedCanister = default;

        await server.WaitPost(() =>
        {
            ore = entMan.SpawnEntity("SteelOre1", map.GridCoords);
            apple = entMan.SpawnEntity("FoodApple", map.GridCoords);
            bar = entMan.SpawnEntity("XenobioAdamantineBar", map.GridCoords);
            canister = entMan.SpawnEntity("FrezonCanister", map.GridCoords);
            plain = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            purchasedApple = entMan.SpawnEntity("FoodApple", map.GridCoords);
            entMan.EnsureComponent<CargoPurchasedComponent>(purchasedApple);
            purchasedCanister = entMan.SpawnEntity("FrezonCanister", map.GridCoords);
            entMan.EnsureComponent<CargoPurchasedComponent>(purchasedCanister);

            market.ResetModifiers();
            market.SetModifier(MarketCategory.Ore, 2f);
            market.SetModifier(MarketCategory.Botany, 0.5f);
            market.SetModifier(MarketCategory.Xenobiology, 2f);
            market.SetModifier(MarketCategory.Gases, 2f);
        });

        await server.WaitAssertion(() =>
        {
            var baseCanister = pricing.GetPrice(canister);
            Assert.Multiple(() =>
            {
                Assert.That(market.GetSellModifier(ore), Is.EqualTo(2f), "Ore must use the ore market.");
                Assert.That(market.GetSellModifier(apple), Is.EqualTo(0.5f), "Produce must use the botany market.");
                Assert.That(market.GetSellModifier(bar), Is.EqualTo(2f), "Xenobio goods must use the xenobiology market.");
                Assert.That(market.GetSellModifier(canister), Is.EqualTo(2f), "Gas containers must use the gas market.");
                Assert.That(market.GetSellModifier(plain), Is.EqualTo(1f), "Uncategorized goods must not swing.");
                Assert.That(market.GetSellModifier(purchasedApple), Is.EqualTo(1f), "Cargo-purchased produce must not swing.");
                Assert.That(market.GetSellModifier(purchasedCanister), Is.EqualTo(1f), "Cargo-purchased gas must not swing.");

                Assert.That(market.GetSellPrice(ore), Is.EqualTo(pricing.GetPrice(ore) * 2).Within(0.01));
                Assert.That(market.GetSellPrice(apple), Is.EqualTo(pricing.GetPrice(apple) * 0.5).Within(0.01));
                Assert.That(market.GetSellPrice(bar), Is.EqualTo(pricing.GetPrice(bar) * 2).Within(0.01));
                Assert.That(market.GetSellPrice(plain), Is.EqualTo(pricing.GetPrice(plain)).Within(0.01));
                Assert.That(market.GetSellPrice(purchasedApple), Is.EqualTo(pricing.GetPrice(purchasedApple)).Within(0.01));
                Assert.That(market.GetSellPrice(purchasedCanister), Is.EqualTo(pricing.GetPrice(purchasedCanister)).Within(0.01));

                // Only the gas part swings; the 200 credit canister itself does not double.
                Assert.That(market.GetSellPrice(canister), Is.GreaterThan(baseCanister));
                Assert.That(market.GetSellPrice(canister), Is.EqualTo(baseCanister + (baseCanister - 200)).Within(0.01),
                    "Only the gas part should double, not the 200 credit canister.");
            });
            market.ResetModifiers();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RerollStaysInRangeAndIsCentered()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var market = server.System<MarketPriceSystem>();
        var random = server.ResolveDependency<IRobustRandom>();

        await server.WaitPost(() =>
        {
            market.ResetModifiers();
            random.SetSeed(20261224);
            var sum = 0.0;
            var count = 0;
            var sawFloor = false;
            var sawPeak = false;
            for (var i = 0; i < 2000; i++)
            {
                market.Reroll();
                foreach (var category in System.Enum.GetValues<MarketCategory>())
                {
                    var value = market.GetModifier(category);
                    Assert.That(value, Is.InRange(MarketPriceSystem.MinMultiplier, MarketPriceSystem.MaxMultiplier));
                    sum += value;
                    count++;
                    sawFloor |= value <= MarketPriceSystem.MinMultiplier;
                    sawPeak |= value >= MarketPriceSystem.MaxMultiplier;
                }
            }
            Assert.That(count, Is.GreaterThan(0));
            Assert.That(sum / count, Is.InRange(0.95, 1.15), "Market rolls must not systematically inflate payouts.");
            Assert.That(sawFloor, Is.True, "Extreme falls must occur sometimes.");
            Assert.That(sawPeak, Is.True, "Extreme peaks must occur sometimes.");
            market.ResetModifiers();
            random.SetSeed(534);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PalletSaleUsesMarketPrices()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var market = server.System<MarketPriceSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid console = default;
        EntityUid actor = default;
        EntityUid ore = default;
        EntityUid apple = default;
        EntityUid purchasedApple = default;
        var expectedCash = 0;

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

            ore = entMan.SpawnEntity("GoldOre1", new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            apple = entMan.SpawnEntity("FoodApple", new EntityCoordinates(grid.Owner, new Vector2(1.6f, 1.5f)));
            purchasedApple = entMan.SpawnEntity("FoodApple", new EntityCoordinates(grid.Owner, new Vector2(1.4f, 1.5f)));
            entMan.EnsureComponent<CargoPurchasedComponent>(purchasedApple);

            market.ResetModifiers();
            market.SetModifier(MarketCategory.Ore, 2f);
            market.SetModifier(MarketCategory.Botany, 0.5f);
            expectedCash = (int) System.Math.Round(market.GetSellPrice(ore) + market.GetSellPrice(apple) + market.GetSellPrice(purchasedApple));
        });

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = actor });
            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(ore), Is.True);
                Assert.That(entMan.Deleted(apple), Is.True);
                Assert.That(entMan.Deleted(purchasedApple), Is.True);
                Assert.That(GetCash(entMan), Is.EqualTo(expectedCash));
            });
            market.ResetModifiers();
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CargoPurchasedMarkerSurvivesSplitAndBlocksMerge()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var market = server.System<MarketPriceSystem>();
        var stacks = server.System<StackSystem>();

        EntityUid marked = default;
        EntityUid regular = default;
        EntityUid split = default;

        await server.WaitPost(() =>
        {
            marked = entMan.SpawnEntity("SteelOre1", map.GridCoords);
            regular = entMan.SpawnEntity("SteelOre1", map.GridCoords);
            split = entMan.SpawnEntity("SteelOre1", map.GridCoords);
            entMan.EnsureComponent<CargoPurchasedComponent>(marked);
            market.ResetModifiers();
            market.SetModifier(MarketCategory.Ore, 2f);

            var splitEvent = new StackSplitEvent(split);
            entMan.EventBus.RaiseLocalEvent(marked, ref splitEvent);
            Assert.That(entMan.HasComponent<CargoPurchasedComponent>(split), Is.True, "Split stacks must keep the cargo-purchased marker.");

            var markedStack = new Entity<StackComponent?>(marked, entMan.GetComponent<StackComponent>(marked));
            var regularStack = new Entity<StackComponent?>(regular, entMan.GetComponent<StackComponent>(regular));
            Assert.That(stacks.TryMergeStacks(markedStack, regularStack, out _), Is.False, "Cargo-purchased and regular stacks must not merge.");
            Assert.That(stacks.TryMergeStacks(regularStack, markedStack, out _), Is.False, "Cargo-purchased and regular stacks must not merge.");
        });

        await server.WaitAssertion(() =>
        {
            market.ResetModifiers();
        });

        await pair.CleanReturnAsync();
    }

    private static int GetCash(IEntityManager entMan)
    {
        return entMan.EntityQuery<StackComponent>()
            .Where(stack => entMan.GetComponent<MetaDataComponent>(stack.Owner).EntityPrototype?.ID == "SpaceCash")
            .Sum(stack => stack.Count);
    }
}
