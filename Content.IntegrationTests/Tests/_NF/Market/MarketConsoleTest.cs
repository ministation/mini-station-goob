// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server._NF.Market.Components;
using Content.Shared._NF.Market;
using Content.Shared._NF.Market.BUI;
using Content.Shared._NF.Market.Events;
using Content.Shared.GameTicking;
using Content.Shared.Storage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._NF.Market;

[TestFixture]
public sealed class MarketConsoleTest
{
    [Test]
    public async Task MarketConsoleTracksSalesAndPurchases()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            InLobby = true,
        });

        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitPost(() =>
        {
            ticker.SetGamePreset("Sandbox");
            ticker.ClearGameRules();
            ticker.ToggleReadyAll(true);
            ticker.StartRound(force: true);
        });

        await PoolManager.WaitUntil(server,
            () => ticker.RunLevel == GameRunLevel.InRound && pair.Player?.AttachedEntity != null,
            maxTicks: 600);

        var session = pair.Player!;
        var mob = session.AttachedEntity!.Value;
        var user = session.UserId.UserId;
        var db = server.ResolveDependency<IServerDbManager>();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var uiSystem = server.System<SharedUserInterfaceSystem>();
        var pricing = server.System<PricingSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()[ "Plating" ];

        await pair.CreateTestMap();

        // Top up the personal account so the test does not depend on the starting grant.
        Assert.That(await db.ChangePayrollBalance(user, false, 50000), Is.Not.Null);

        EntityUid marketGrid = default;
        EntityUid console = default;
        EntityUid machine = default;
        var expectedSheetPrice = 0d;

        await server.WaitPost(() =>
        {
            mapSystem.CreateMap(out var mapId);
            var grid = mapSystem.CreateGridEntity(mapId);
            for (var x = 0; x <= 4; x++)
                mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));

            marketGrid = grid.Owner;
            entMan.EnsureComponent<CargoMarketDataComponent>(marketGrid);

            console = entMan.SpawnEntity("ComputerTabletopMarketConsoleNFNormal", new EntityCoordinates(marketGrid, 1.5f, 0.5f));
            machine = entMan.SpawnEntity("CrateMachine", new EntityCoordinates(marketGrid, 2.5f, 0.5f));
            transform.AnchorEntity(machine);
            // The crate machine only animates while powered; it needs no APC in this test.
            entMan.GetComponent<ApcPowerReceiverComponent>(machine).NeedsPower = false;

            var soldSheet = entMan.SpawnEntity("SheetSteel1", new EntityCoordinates(marketGrid, 0.5f, 0.5f));
            expectedSheetPrice = pricing.GetPrice(soldSheet);

            var soldEvent = new EntitySoldEvent(new HashSet<EntityUid> { soldSheet }, marketGrid, marketGrid);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref soldEvent);
        });

        // 1. A sold item is recorded in the grid market with its count, price and stack prototype.
        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new BoundUIOpenedEvent(MarketConsoleUiKey.Default, console, mob));
            Assert.That(uiSystem.TryGetUiState<MarketConsoleInterfaceState>(console, MarketConsoleUiKey.Default, out var state), Is.True,
                "Opening the market console must publish a UI state");
            Assert.That(state, Is.Not.Null);

            var entry = state!.MarketDataList.SingleOrDefault(md => md.Prototype == "SheetSteel1");
            Assert.That(entry, Is.Not.Null, "The sold steel sheet must appear in the grid market");
            Assert.That(entry!.Quantity, Is.EqualTo(1), "The market must record the sold stack count");
            Assert.That(entry.Price, Is.EqualTo(expectedSheetPrice).Within(0.001), "The market must record the pricing system price");
            Assert.That(entry.StackPrototype?.Id, Is.EqualTo("Steel"), "The market must record the stack prototype");
            Assert.That(state.MarketModifier, Is.EqualTo(6f), "The normal market console must apply a 6x modifier");
            Assert.That(state.CartDataList, Is.Empty, "The cart must start empty");
        });

        // 2. Moving the item to the cart updates the market and the cart state.
        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new MarketConsoleCartMessage(1, "SheetSteel1") { Actor = mob });
        });

        var expectedTotal = 0;
        var creditsBeforePurchase = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(uiSystem.TryGetUiState<MarketConsoleInterfaceState>(console, MarketConsoleUiKey.Default, out var state), Is.True);
            Assert.That(state!.CartDataList, Has.Count.EqualTo(1), "Adding to the cart must move the item there");
            Assert.That(state.CartDataList[0].Prototype, Is.EqualTo("SheetSteel1"));
            Assert.That(state.CartDataList[0].Quantity, Is.EqualTo(1));
            Assert.That(state.MarketDataList, Is.Empty, "Adding to the cart must remove the item from the market");
            Assert.That(state.CartBalance, Is.EqualTo((int)Math.Round(expectedSheetPrice * state.MarketModifier)));
            expectedTotal = state.CartBalance + state.TransactionCost;
            Assert.That(state.TransactionCost, Is.GreaterThan(0));
        });

        creditsBeforePurchase = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        var expectedCredits = creditsBeforePurchase - expectedTotal;

        // Purchasing debits cart value times the market modifier plus the transaction cost and dispenses a crate.
        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new MarketPurchaseMessage { Actor = mob });
        });

        await PoolManager.WaitUntil(server,
            async () => (await db.ChangePayrollBalance(user, false, 0))?.Credits == expectedCredits,
            maxTicks: 600);
        await PoolManager.WaitUntil(server, () => CountCrates(marketGrid) == 1, maxTicks: 1200);

        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(expectedCredits),
            "The purchase must debit cart value times modifier plus the transaction cost");

        await server.WaitAssertion(() =>
        {
            EntityUid crate = default;
            var found = false;
            var crates = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (crates.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid == marketGrid && meta.EntityPrototype?.ID == "CrateGenericSteel")
                {
                    crate = uid;
                    found = true;
                    break;
                }
            }

            Assert.That(found, Is.True, "The crate machine must spawn a crate after the purchase");
            Assert.That(entMan.TryGetComponent<EntityStorageComponent>(crate, out var storage), Is.True);
            Assert.That(storage!.Contents.ContainedEntities, Has.Count.EqualTo(1), "The crate must contain the purchased steel sheet");
            Assert.That(entMan.GetComponent<MetaDataComponent>(storage.Contents.ContainedEntities[0]).EntityPrototype?.ID,
                Is.EqualTo("SheetSteel1"));

            Assert.That(uiSystem.TryGetUiState<MarketConsoleInterfaceState>(console, MarketConsoleUiKey.Default, out var state), Is.True);
            Assert.That(state!.CartDataList, Is.Empty, "A successful purchase must clear the cart");
            Assert.That(state.MarketDataList, Is.Empty, "An item moved to the cart must stay out of the market");
        });

        // 3. Without a free crate machine the purchase must neither debit the account nor clear the cart.
        EntityUid emptyGrid = default;
        EntityUid emptyConsole = default;
        await server.WaitPost(() =>
        {
            mapSystem.CreateMap(out var mapId);
            var grid = mapSystem.CreateGridEntity(mapId);
            for (var x = 0; x <= 2; x++)
                mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));

            emptyGrid = grid.Owner;
            entMan.EnsureComponent<CargoMarketDataComponent>(emptyGrid);
            emptyConsole = entMan.SpawnEntity("ComputerTabletopMarketConsoleNFNormal", new EntityCoordinates(emptyGrid, 1.5f, 0.5f));

            var soldSheet = entMan.SpawnEntity("SheetSteel1", new EntityCoordinates(emptyGrid, 0.5f, 0.5f));
            var soldEvent = new EntitySoldEvent(new HashSet<EntityUid> { soldSheet }, emptyGrid, emptyGrid);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref soldEvent);

            entMan.EventBus.RaiseLocalEvent(emptyConsole, new BoundUIOpenedEvent(MarketConsoleUiKey.Default, emptyConsole, mob));
            entMan.EventBus.RaiseLocalEvent(emptyConsole, new MarketConsoleCartMessage(1, "SheetSteel1") { Actor = mob });
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(uiSystem.TryGetUiState<MarketConsoleInterfaceState>(emptyConsole, MarketConsoleUiKey.Default, out var state), Is.True);
            Assert.That(state!.CartDataList, Has.Count.EqualTo(1), "The cart must contain the item before the failed purchase");
        });

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(emptyConsole, new MarketPurchaseMessage { Actor = mob });
        });

        await server.WaitRunTicks(5);

        Assert.That((await db.ChangePayrollBalance(user, false, 0))!.Value.Credits, Is.EqualTo(expectedCredits),
            "A purchase without an available crate machine must not debit the personal account");

        await server.WaitAssertion(() =>
        {
            Assert.That(uiSystem.TryGetUiState<MarketConsoleInterfaceState>(emptyConsole, MarketConsoleUiKey.Default, out var state), Is.True);
            Assert.That(state!.CartDataList, Has.Count.EqualTo(1), "A failed purchase must keep the cart");
            Assert.That(state.CartDataList[0].Prototype, Is.EqualTo("SheetSteel1"));
            Assert.That(CountCrates(emptyGrid), Is.EqualTo(0), "No crate may be spawned without a crate machine");
        });

        await pair.CleanReturnAsync();

        int CountCrates(EntityUid gridUid)
        {
            var count = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out _, out var meta, out var xform))
            {
                if (xform.GridUid == gridUid && meta.EntityPrototype?.ID == "CrateGenericSteel")
                    count++;
            }
            return count;
        }
    }
}