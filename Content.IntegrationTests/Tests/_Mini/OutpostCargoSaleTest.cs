// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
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
    public async Task TradeOutpostSaleConsolePaysSellerInCash()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var cargo = server.System<CargoSystem>();
        var pricing = server.System<PricingSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid item = default;
        StationBankAccountComponent bank = default!;
        var expectedPrice = 0;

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
            entMan.EnsureComponent<TradeStationComponent>(grid.Owner);

            var pallet = entMan.SpawnEntity("CargoPalletSell",
                new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            transform.AnchorEntity(pallet);

            console = entMan.SpawnEntity("ComputerPalletConsole",
                new EntityCoordinates(grid.Owner, new Vector2(2.5f, 1.5f)));
            actor = entMan.SpawnEntity("MobHuman",
                new EntityCoordinates(grid.Owner, new Vector2(3.5f, 1.5f)));
            item = entMan.SpawnEntity("FoodApple",
                new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));

            expectedPrice = (int) Math.Round(pricing.GetPrice(item));
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(expectedPrice, Is.GreaterThan(0), "the test item must have a sell value");

            var before = cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);
            var ev = new CargoPalletSellMessage { Actor = actor };
            entMan.EventBus.RaiseLocalEvent(console, ev);
            var after = cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(item), Is.True, "sold goods must be removed from the pallet");
                Assert.That(after, Is.EqualTo(before), "an outpost sale must not use the station cargo account");
                Assert.That(GetCash(entMan), Is.EqualTo(expectedPrice),
                    "the seller must receive the appraisal value in cash");
            });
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
