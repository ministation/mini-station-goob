// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class OutpostCargoSaleTest
{
    [Test]
    public async Task OutpostSaleConsolesPaySellerInCash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var cargo = server.System<CargoSystem>();
        var market = server.System<MarketPriceSystem>();
        var pricing = server.System<PricingSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        StationBankAccountComponent bank = default!;

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = 0; x <= 4; x++)
            {
                for (var y = 0; y <= 3; y++)
                    mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            stationSystem.AddGridToStation(station, grid.Owner);
            market.ResetModifiers();

            var pallet = entMan.SpawnEntity("CargoPalletSell",
                new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            transform.AnchorEntity(pallet);

            console = entMan.SpawnEntity("ComputerPalletConsole",
                new EntityCoordinates(grid.Owner, new Vector2(2.5f, 1.5f)));
            actor = entMan.SpawnEntity("MobHuman",
                new EntityCoordinates(grid.Owner, new Vector2(3.5f, 1.5f)));
        });

        await server.WaitAssertion(() =>
        {
            var gridUid = map.Grid.Owner;

            // Trade stations, adventurer outposts and late join outposts (such as the NFSD one)
            // all pay the seller in cash instead of crediting the station cargo account.
            foreach (var marker in new[] { "TradeStation", "AdventurerOutpost", "LateJoinOutpost" })
            {
                SetOutpostMarker(entMan, gridUid, marker);
                var item = entMan.SpawnEntity("FoodApple",
                    new EntityCoordinates(gridUid, new Vector2(1.5f, 1.5f)));
                var expectedPrice = (int) Math.Round(pricing.GetPrice(item));
                Assert.That(expectedPrice, Is.GreaterThan(0), $"the test item must have a sell value ({marker})");

                var beforeBank = cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);
                var beforeCash = GetCash(entMan);
                var ev = new CargoPalletSellMessage { Actor = actor };
                entMan.EventBus.RaiseLocalEvent(console, ev);

                Assert.Multiple(() =>
                {
                    Assert.That(entMan.Deleted(item), Is.True, $"sold goods must be removed from the pallet ({marker})");
                    Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(beforeBank),
                        $"an outpost sale must not use the station cargo account ({marker})");
                    Assert.That(GetCash(entMan), Is.EqualTo(beforeCash + expectedPrice),
                        $"the seller must receive the appraisal value in cash ({marker})");
                });
            }

            // A plain station grid still credits the station cargo account instead of paying cash.
            SetOutpostMarker(entMan, gridUid, null);
            var stationItem = entMan.SpawnEntity("FoodApple",
                new EntityCoordinates(gridUid, new Vector2(1.5f, 1.5f)));
            var stationPrice = (int) Math.Round(pricing.GetPrice(stationItem));
            var stationBefore = cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);
            var cashBefore = GetCash(entMan);
            entMan.EventBus.RaiseLocalEvent(console, new CargoPalletSellMessage { Actor = actor });
            var expectedPrimary = (int) Math.Round(bank.PrimaryCut * stationPrice);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(stationItem), Is.True, "sold goods must be removed from the pallet");
                Assert.That(GetCash(entMan), Is.EqualTo(cashBefore), "a station sale must not pay cash");
                Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount),
                    Is.EqualTo(stationBefore + expectedPrimary), "a station sale must credit the station cargo account");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static void SetOutpostMarker(IEntityManager entMan, EntityUid grid, string marker)
    {
        entMan.RemoveComponent<TradeStationComponent>(grid);
        entMan.RemoveComponent<AdventurerOutpostComponent>(grid);
        entMan.RemoveComponent<LateJoinOutpostComponent>(grid);

        switch (marker)
        {
            case "TradeStation":
                entMan.EnsureComponent<TradeStationComponent>(grid);
                break;
            case "AdventurerOutpost":
                entMan.EnsureComponent<AdventurerOutpostComponent>(grid);
                break;
            case "LateJoinOutpost":
                entMan.EnsureComponent<LateJoinOutpostComponent>(grid);
                break;
        }
    }

    private static int GetCash(IEntityManager entMan)
    {
        return entMan.EntityQuery<StackComponent>()
            .Where(stack => entMan.GetComponent<MetaDataComponent>(stack.Owner).EntityPrototype?.ID == "SpaceCash")
            .Sum(stack => stack.Count);
    }
}
