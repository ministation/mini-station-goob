// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests;

[TestFixture]
public sealed class CargoOutpostPaymentTest
{
    private const string ProductId = "FoodPizza";
    private const int ProductCost = 1600;

    [Test]
    public async Task OutpostCargoOrderUsesPersonalAccount()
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
        Assert.That(session.AttachedEntity, Is.Not.Null, "The round-start player must control a mob.");
        var mob = session.AttachedEntity!.Value;
        var db = server.ResolveDependency<IServerDbManager>();
        var user = session.UserId.UserId;
        var initialWallet = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(initialWallet?.Credits, Is.EqualTo(4000));

        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var cargo = server.System<CargoSystem>();
        var uiSystem = server.System<SharedUserInterfaceSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var map = await pair.CreateTestMap();

        EntityUid station = default;
        EntityUid console = default;
        StationBankAccountComponent bank = default!;
        StationCargoOrderDatabaseComponent orderDb = default!;
        CargoOrderConsoleComponent consoleComp = default!;
        var plainConsole = false;
        var adventurerOutpost = false;
        var tradeOutpost = false;
        var lateJoinOutpost = false;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            orderDb = entMan.EnsureComponent<StationCargoOrderDatabaseComponent>(station);
            orderDb.Orders[bank.PrimaryAccount] = new List<CargoOrderData>();
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);
            stationSystem.AddGridToStation(station, grid);

            // A separate trade grid fulfills the orders, so the console grid itself only carries the outpost marker.
            mapSystem.CreateMap(out var tradeMapId);
            var tradeGrid = mapSystem.CreateGridEntity(tradeMapId);
            for (var x = 0; x <= 2; x++)
                mapSystem.SetTile(tradeGrid.Owner, tradeGrid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));
            stationSystem.AddGridToStation(station, tradeGrid.Owner);
            entMan.EnsureComponent<TradeStationComponent>(tradeGrid.Owner);
            foreach (var position in new[] { new Vector2(0.5f, 0.5f), new Vector2(2.5f, 0.5f) })
            {
                var pallet = entMan.SpawnEntity("CargoPalletBuy", new EntityCoordinates(tradeGrid.Owner, position));
                transform.AnchorEntity(pallet);
            }

            console = entMan.SpawnEntity("ComputerTabletopCargoOrders", new EntityCoordinates(grid, 0.5f, 0.5f));
            consoleComp = entMan.GetComponent<CargoOrderConsoleComponent>(console);
            entMan.EnsureComponent<AccessComponent>(mob).Tags.Add("Cargo");
            transform.SetCoordinates(mob, new EntityCoordinates(grid, 0.5f, 0.5f));

            plainConsole = cargo.IsOutpostConsole(console);
            entMan.EnsureComponent<AdventurerOutpostComponent>(grid);
            adventurerOutpost = cargo.IsOutpostConsole(console);
            entMan.RemoveComponent<AdventurerOutpostComponent>(grid);
            entMan.EnsureComponent<TradeStationComponent>(grid);
            tradeOutpost = cargo.IsOutpostConsole(console);
            entMan.RemoveComponent<TradeStationComponent>(grid);
            entMan.EnsureComponent<LateJoinOutpostComponent>(grid);
            lateJoinOutpost = cargo.IsOutpostConsole(console);
            entMan.RemoveComponent<LateJoinOutpostComponent>(grid);
            entMan.EnsureComponent<AdventurerOutpostComponent>(grid);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(plainConsole, Is.False, "A station console must not use the personal account");
                Assert.That(adventurerOutpost, Is.True, "Adventurer outpost consoles must use the personal account");
                Assert.That(tradeOutpost, Is.True, "Trade station consoles must use the personal account");
                Assert.That(lateJoinOutpost, Is.True, "Late join outpost consoles must use the personal account");
            });

            entMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleAddOrderMessage(null, null, null, ProductId, 1) { Actor = mob });
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1));
            Assert.That(uiSystem.TryGetUiState<CargoConsoleInterfaceState>(console, CargoConsoleUiKey.Orders, out var state), Is.True);
            Assert.That(state!.PersonalAccount, Is.True);
        });

        await server.WaitAssertion(() =>
        {
            var orderId = orderDb.Orders[bank.PrimaryAccount][0].OrderId;
            entMan.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(orderId) { Actor = mob });
        });

        await PoolManager.WaitUntil(server, () => orderDb.Orders[bank.PrimaryAccount].Count == 0, maxTicks: 600);

        var afterOutpost = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterOutpost?.Credits, Is.EqualTo(4000 - ProductCost), "The outpost order must debit the personal account");
        await server.WaitAssertion(() =>
        {
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000),
                "An outpost order must not use the station cargo account");
        });

        // The same console on a regular station grid must fall back to the station bank.
        await server.WaitAssertion(() =>
        {
            entMan.RemoveComponent<AdventurerOutpostComponent>(map.Grid.Owner);
            entMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleAddOrderMessage(null, null, null, ProductId, 1) { Actor = mob });
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1));
            Assert.That(uiSystem.TryGetUiState<CargoConsoleInterfaceState>(console, CargoConsoleUiKey.Orders, out var state), Is.True);
            Assert.That(state!.PersonalAccount, Is.False);
        });

        await server.WaitAssertion(() =>
        {
            var orderId = orderDb.Orders[bank.PrimaryAccount][0].OrderId;
            entMan.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(orderId) { Actor = mob });
        });

        await PoolManager.WaitUntil(server, () => orderDb.Orders[bank.PrimaryAccount].Count == 0, maxTicks: 600);

        var afterStation = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterStation?.Credits, Is.EqualTo(4000 - ProductCost), "A station console must not debit the personal account");
        await server.WaitAssertion(() =>
        {
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000 - ProductCost),
                "A station console must still debit the station cargo account");
        });

        // A failed delivery must refund the personal debit and leave the order unapproved.
        await server.WaitAssertion(() =>
        {
            entMan.EnsureComponent<AdventurerOutpostComponent>(map.Grid.Owner);
            entMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleAddOrderMessage(null, null, null, ProductId, 1) { Actor = mob });
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1));
        });

        await server.WaitAssertion(() =>
        {
            var orderId = orderDb.Orders[bank.PrimaryAccount][0].OrderId;
            entMan.EventBus.RaiseLocalEvent(console, new CargoConsoleApproveOrderMessage(orderId) { Actor = mob });
        });

        // The deny sound fires inside the delivery callback, after the debit and before the refund finishes.
        await PoolManager.WaitUntil(server, () => consoleComp.NextDenySoundTime != TimeSpan.Zero, maxTicks: 600);
        await PoolManager.WaitUntil(server,
            async () => (await db.ChangePayrollBalance(user, false, 0))?.Credits == 4000 - ProductCost,
            maxTicks: 600);

        var afterFailure = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterFailure?.Credits, Is.EqualTo(4000 - ProductCost), "A failed delivery must refund the personal debit");
        await server.WaitAssertion(() =>
        {
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1));
            Assert.That(orderDb.Orders[bank.PrimaryAccount][0].Approved, Is.False);
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000 - ProductCost),
                "A failed outpost order must not touch the station cargo account");
        });

        await pair.CleanReturnAsync();
    }
}
