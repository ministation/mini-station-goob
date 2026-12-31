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
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()[ "Plating" ];
        var map = await pair.CreateTestMap();

        EntityUid station = default;
        EntityUid outpostConsole = default;
        EntityUid stationConsole = default;
        StationBankAccountComponent bank = default!;
        StationCargoOrderDatabaseComponent orderDb = default!;
        CargoOrderConsoleComponent outpostConsoleComp = default!;
        var plainConsole = false;
        var adventurerOutpost = false;
        var tradeOutpost = false;
        var lateJoinOutpost = false;
        var pirateOutpost = false;

        await server.WaitPost(() =>
        {
            var stationGrid = map.Grid.Owner;
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            orderDb = entMan.EnsureComponent<StationCargoOrderDatabaseComponent>(station);
            orderDb.Orders[bank.PrimaryAccount] = new List<CargoOrderData>();
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);
            stationSystem.AddGridToStation(station, stationGrid);

            // A separate trade grid fulfills the orders, so the console grids only carry the outpost markers.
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

            mapSystem.CreateMap(out var outpostMapId);
            var outpostGrid = mapSystem.CreateGridEntity(outpostMapId);
            mapSystem.SetTile(outpostGrid.Owner, outpostGrid.Comp, new Vector2i(0, 0), new Tile(tileDef.TileId));
            stationSystem.AddGridToStation(station, outpostGrid.Owner);
            outpostConsole = entMan.SpawnEntity("ComputerTabletopCargoOrders", new EntityCoordinates(outpostGrid.Owner, 0.5f, 0.5f));
            outpostConsoleComp = entMan.GetComponent<CargoOrderConsoleComponent>(outpostConsole);

            stationConsole = entMan.SpawnEntity("ComputerCargoOrders", new EntityCoordinates(stationGrid, 0.5f, 0.5f));

            // The trade mall console is public: the player must not need Cargo access.
            var mobAccess = entMan.EnsureComponent<AccessComponent>(mob);
            mobAccess.Tags.Remove("Cargo");
            mobAccess.Tags.Remove("Shipyard");
            transform.SetCoordinates(mob, new EntityCoordinates(stationGrid, 0.5f, 0.5f));

            plainConsole = cargo.IsOutpostConsole(outpostConsole);
            entMan.EnsureComponent<AdventurerOutpostComponent>(outpostGrid.Owner);
            adventurerOutpost = cargo.IsOutpostConsole(outpostConsole);
            entMan.RemoveComponent<AdventurerOutpostComponent>(outpostGrid.Owner);
            entMan.EnsureComponent<TradeStationComponent>(outpostGrid.Owner);
            tradeOutpost = cargo.IsOutpostConsole(outpostConsole);
            entMan.RemoveComponent<TradeStationComponent>(outpostGrid.Owner);
            entMan.EnsureComponent<LateJoinOutpostComponent>(outpostGrid.Owner);
            lateJoinOutpost = cargo.IsOutpostConsole(outpostConsole);
            entMan.RemoveComponent<LateJoinOutpostComponent>(outpostGrid.Owner);
            entMan.EnsureComponent<PirateOutpostComponent>(outpostGrid.Owner);
            pirateOutpost = cargo.IsOutpostConsole(outpostConsole);
            entMan.RemoveComponent<PirateOutpostComponent>(outpostGrid.Owner);
            entMan.EnsureComponent<AdventurerOutpostComponent>(outpostGrid.Owner);
        });

        int CountCrates()
        {
            var count = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "CrateFoodPizza")
                    count++;
            }
            return count;
        }

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(plainConsole, Is.False, "A station console must not use the personal account");
                Assert.That(adventurerOutpost, Is.True, "Adventurer outpost consoles must use the personal account");
                Assert.That(tradeOutpost, Is.True, "Trade station consoles must use the personal account");
                Assert.That(lateJoinOutpost, Is.True, "Late join outpost consoles must use the personal account");
                Assert.That(pirateOutpost, Is.True, "Pirate outpost consoles must use the personal account");
                Assert.That(entMan.GetComponent<AccessReaderComponent>(outpostConsole).AccessLists, Is.Empty,
                    "The trade mall cargo console must be public");
                Assert.That(outpostConsoleComp.AllowedGroups, Has.Count.EqualTo(1));
                Assert.That(outpostConsoleComp.AllowedGroups[0].Id, Is.EqualTo("market"),
                    "The trade mall cargo console must only offer market products");
                Assert.That(outpostConsoleComp.EditableRequesterName, Is.True);
                Assert.That(CountCrates(), Is.EqualTo(0));
            });
        });

        // An outpost order is paid from the personal account and delivered immediately, without approval.
        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(outpostConsole,
                new CargoConsoleAddOrderMessage("Adventurer", null, null, ProductId, 1) { Actor = mob });
        });

        await PoolManager.WaitUntil(server,
            async () => (await db.ChangePayrollBalance(user, false, 0))?.Credits == 4000 - ProductCost,
            maxTicks: 600);

        var afterOutpost = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterOutpost?.Credits, Is.EqualTo(4000 - ProductCost), "The outpost order must debit the personal account");
        await server.WaitAssertion(() =>
        {
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Is.Empty,
                "An outpost order must not be stored in the station order database");
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000),
                "An outpost order must not use the station cargo account");
            Assert.That(uiSystem.TryGetUiState<CargoConsoleInterfaceState>(outpostConsole, CargoConsoleUiKey.Orders, out var state), Is.True);
            Assert.That(state!.PersonalAccount, Is.True);
            Assert.That(state.Orders, Is.Empty, "The outpost console must not show station orders");
            Assert.That(state.Count, Is.EqualTo(0));
            Assert.That(CountCrates(), Is.EqualTo(1), "The outpost order must be delivered");
        });

        // A regular station console still requires approval and uses the station bank.
        await server.WaitPost(() =>
        {
            entMan.EnsureComponent<AccessComponent>(mob).Tags.Add("Cargo");
            entMan.EventBus.RaiseLocalEvent(stationConsole,
                new CargoConsoleAddOrderMessage(null, null, null, ProductId, 1) { Actor = mob });
        });

        var stationOrderId = 0;
        await server.WaitAssertion(() =>
        {
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1));
            Assert.That(orderDb.Orders[bank.PrimaryAccount][0].Approved, Is.False);
            Assert.That(uiSystem.TryGetUiState<CargoConsoleInterfaceState>(stationConsole, CargoConsoleUiKey.Orders, out var state), Is.True);
            Assert.That(state!.PersonalAccount, Is.False);
            stationOrderId = orderDb.Orders[bank.PrimaryAccount][0].OrderId;

            // The outpost console shares the station database, but it must not approve or remove station orders.
            entMan.EventBus.RaiseLocalEvent(outpostConsole, new CargoConsoleApproveOrderMessage(stationOrderId) { Actor = mob });
            entMan.EventBus.RaiseLocalEvent(outpostConsole, new CargoConsoleRemoveOrderMessage(stationOrderId));
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Has.Count.EqualTo(1),
                "An outpost console must not approve or remove station orders");
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000));
            Assert.That(uiSystem.TryGetUiState<CargoConsoleInterfaceState>(outpostConsole, CargoConsoleUiKey.Orders, out var outpostState), Is.True);
            Assert.That(outpostState!.Orders, Is.Empty, "The outpost console must not show station orders");
        });

        var walletBeforeApprove = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(walletBeforeApprove?.Credits, Is.EqualTo(4000 - ProductCost));

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(stationConsole, new CargoConsoleApproveOrderMessage(stationOrderId) { Actor = mob });
        });

        await PoolManager.WaitUntil(server,
            () => orderDb.Orders[bank.PrimaryAccount].Count == 0 &&
                  cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount) == 5000 - ProductCost,
            maxTicks: 600);

        var afterStation = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterStation?.Credits, Is.EqualTo(4000 - ProductCost), "A station console must not debit the personal account");
        await server.WaitAssertion(() =>
        {
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000 - ProductCost),
                "A station console must still debit the station cargo account");
            Assert.That(CountCrates(), Is.EqualTo(2));
        });

        // A failed outpost delivery must refund the personal debit, leave no order and play the deny sound.
        var walletBeforeFailure = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(walletBeforeFailure?.Credits, Is.EqualTo(4000 - ProductCost));

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(outpostConsole,
                new CargoConsoleAddOrderMessage(null, null, null, ProductId, 1) { Actor = mob });
        });

        await PoolManager.WaitUntil(server, () => outpostConsoleComp.NextDenySoundTime != TimeSpan.Zero, maxTicks: 600);
        await PoolManager.WaitUntil(server,
            async () => (await db.ChangePayrollBalance(user, false, 0))?.Credits == 4000 - ProductCost,
            maxTicks: 600);

        var afterFailure = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterFailure?.Credits, Is.EqualTo(4000 - ProductCost), "A failed delivery must refund the personal debit");
        await server.WaitAssertion(() =>
        {
            Assert.That(orderDb.Orders[bank.PrimaryAccount], Is.Empty,
                "A failed outpost order must not stay in the order database");
            Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000 - ProductCost),
                "A failed outpost order must not touch the station cargo account");
            Assert.That(CountCrates(), Is.EqualTo(2), "A failed outpost order must not deliver anything");
            Assert.That(outpostConsoleComp.NextDenySoundTime, Is.Not.EqualTo(TimeSpan.Zero));
        });

        await pair.CleanReturnAsync();
    }
}
