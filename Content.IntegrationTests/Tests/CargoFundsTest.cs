// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests;

[TestFixture]
public sealed class CargoFundsTest
{
    [Test]
    public async Task WithdrawAndTransferFromCargoAccountAreDisabled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var cargo = server.System<CargoSystem>();
        var stationSystem = server.System<StationSystem>();

        await server.WaitIdleAsync();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;
        StationBankAccountComponent bank = default!;

        var cargoAccount = new ProtoId<CargoAccountPrototype>("Cargo");
        var engineeringAccount = new ProtoId<CargoAccountPrototype>("Engineering");

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            stationSystem.AddGridToStation(station, grid);
            cargo.TrySetBankAccount((station, bank), cargoAccount, 5000);
            cargo.TrySetBankAccount((station, bank), engineeringAccount, 1000);

            console = entMan.SpawnEntity("ComputerCargoOrders", new EntityCoordinates(grid, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            // Cargo access would have allowed the old withdrawal path; it must not bypass the block.
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Add("Cargo");
        });

        await server.WaitAssertion(() =>
        {
            int CargoBalance() => cargo.GetBalanceFromAccount((station, bank), cargoAccount);
            int EngineeringBalance() => cargo.GetBalanceFromAccount((station, bank), engineeringAccount);
            int CashCount() => entMan.EntityQuery<CashComponent>().Count();

            Assert.That(CargoBalance(), Is.EqualTo(5000));
            Assert.That(EngineeringBalance(), Is.EqualTo(1000));
            var cashBefore = CashCount();

            // Withdraw cash from the console account.
            var withdraw = new CargoConsoleWithdrawFundsMessage(null, 500) { Actor = actor };
            entMan.EventBus.RaiseLocalEvent(console, withdraw);
            Assert.That(CargoBalance(), Is.EqualTo(5000), "Withdrawing must not change the cargo account balance");
            Assert.That(CashCount(), Is.EqualTo(cashBefore), "Withdrawing must not spawn cash");

            // Transfer money from the cargo account to another station account.
            var transfer = new CargoConsoleWithdrawFundsMessage(engineeringAccount, 500) { Actor = actor };
            entMan.EventBus.RaiseLocalEvent(console, transfer);
            Assert.That(CargoBalance(), Is.EqualTo(5000), "Transferring must not change the cargo account balance");
            Assert.That(EngineeringBalance(), Is.EqualTo(1000), "Transferring must not credit the target account");
            Assert.That(CashCount(), Is.EqualTo(cashBefore), "Transferring must not spawn cash");
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
