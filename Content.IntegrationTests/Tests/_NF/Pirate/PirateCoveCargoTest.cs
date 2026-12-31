// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.DeviceLinking;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Pirate;

/// <summary>
/// Loads the real pirate cove map and checks that its cargo orders console pays from the
/// buyer's personal account and delivers orders through the linked, powered cargo telepads.
/// </summary>
[TestFixture]
public sealed class PirateCoveCargoTest
{
    private const string ProductId = "FoodPizza";
    private const int ProductCost = 1600;

    [Test]
    public async Task PirateCoveCargoConsoleUsesPersonalAccountAndTelepads()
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

        // Top up the personal account so the test does not depend on the starting grant.
        await db.ChangePayrollBalance(user, false, 50000);
        var walletBefore = (await db.ChangePayrollBalance(user, false, 0))!.Value.Credits;
        Assert.That(walletBefore, Is.GreaterThanOrEqualTo(ProductCost));

        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var mapLoader = server.System<MapLoaderSystem>();
        var stationSystem = server.System<StationSystem>();
        var cargo = server.System<CargoSystem>();

        await pair.CreateTestMap();

        EntityUid station = default;
        EntityUid coveGrid = default;
        EntityUid console = default;
        var telepads = new List<EntityUid>();
        var beforeOutpost = false;
        var afterOutpost = false;

        await server.WaitPost(() =>
        {
            mapSystem.CreateMap(out var coveMapId);
            Assert.That(mapLoader.TryLoadGrid(coveMapId, new ResPath("/Maps/_NF/POI/cove.yml"), out var loaded), Is.True,
                "Pirate Cove map must load.");
            coveGrid = loaded!.Value.Owner;

            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, coveMapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            var bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            var orderDb = entMan.EnsureComponent<StationCargoOrderDatabaseComponent>(station);
            orderDb.Orders[bank.PrimaryAccount] = new List<CargoOrderData>();
            cargo.TrySetBankAccount((station, bank), bank.PrimaryAccount, 5000);
            stationSystem.AddGridToStation(station, coveGrid);

            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid != coveGrid)
                    continue;

                if (meta.EntityPrototype?.ID == "ComputerTabletopCargoOrders")
                    console = uid;
                else if (meta.EntityPrototype?.ID == "CargoTelepad")
                    telepads.Add(uid);
            }

            // PirateOutpost is normally added by the pirate_cove GridSpawnGroup at runtime.
            beforeOutpost = console.IsValid() && cargo.IsOutpostConsole(console);
            entMan.AddComponent<PirateOutpostComponent>(coveGrid);
            afterOutpost = console.IsValid() && cargo.IsOutpostConsole(console);
        });

        await PoolManager.WaitUntil(server,
            () => telepads.Count == 2 &&
                  entMan.GetComponent<ApcPowerReceiverComponent>(telepads[0]).Powered &&
                  entMan.GetComponent<ApcPowerReceiverComponent>(telepads[1]).Powered,
            maxTicks: 600);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(console, Is.Not.EqualTo(EntityUid.Invalid), "Pirate Cove must have a cargo orders console.");
                Assert.That(telepads, Has.Count.EqualTo(2), "Pirate Cove cargo console must be wired to two telepads.");
                Assert.That(beforeOutpost, Is.False, "A console on a plain grid must not use the personal account.");
                Assert.That(afterOutpost, Is.True, "A pirate outpost console must use the personal account.");
            });

            var consoleComp = entMan.GetComponent<CargoOrderConsoleComponent>(console);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<AccessReaderComponent>(console).AccessLists, Is.Empty,
                    "The pirate cargo console must be public");
                Assert.That(consoleComp.AllowedGroups, Has.Count.EqualTo(1));
                Assert.That(consoleComp.AllowedGroups[0].Id, Is.EqualTo("market"),
                    "The pirate cargo console must only offer market products");
                Assert.That(consoleComp.EditableRequesterName, Is.True);
            });

            foreach (var telepad in telepads)
            {
                Assert.That(entMan.GetComponent<DeviceLinkSinkComponent>(telepad).LinkedSources, Does.Contain(console),
                    "Each cargo telepad must be linked to the cargo orders console.");
            }
        });

        // An outpost order is paid from the personal account and delivered by a linked telepad, without approval.
        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console,
                new CargoConsoleAddOrderMessage("Pirate", null, null, ProductId, 1) { Actor = mob });
        });

        await PoolManager.WaitUntil(server,
            async () => (await db.ChangePayrollBalance(user, false, 0))?.Credits == walletBefore - ProductCost,
            maxTicks: 900);
        await PoolManager.WaitUntil(server, () => CountCrates(entMan) == 1, maxTicks: 900);

        var afterOrder = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(afterOrder?.Credits, Is.EqualTo(walletBefore - ProductCost),
            "The pirate outpost order must debit the personal account");

        await server.WaitAssertion(() =>
        {
            var bank = entMan.GetComponent<StationBankAccountComponent>(station);
            var orderDb = entMan.GetComponent<StationCargoOrderDatabaseComponent>(station);
            Assert.Multiple(() =>
            {
                Assert.That(orderDb.Orders[bank.PrimaryAccount], Is.Empty,
                    "A pirate outpost order must not be stored in the station order database");
                Assert.That(cargo.GetBalanceFromAccount((station, bank), bank.PrimaryAccount), Is.EqualTo(5000),
                    "A pirate outpost order must not use the station cargo account");
                Assert.That(CountCrates(entMan), Is.EqualTo(1),
                    "The pirate outpost order must be delivered by the cargo telepad");
            });

            foreach (var telepad in telepads)
            {
                Assert.That(entMan.GetComponent<CargoTelepadComponent>(telepad).CurrentOrders, Is.Empty,
                    "The cargo telepad must have dispatched the order");
            }
        });

        await pair.CleanReturnAsync();
    }

    private static int CountCrates(IEntityManager entMan)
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
}