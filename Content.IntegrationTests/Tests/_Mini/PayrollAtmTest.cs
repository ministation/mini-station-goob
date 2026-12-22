// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.Payroll.UI;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server._Mini.Payroll;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared._Mini.Payroll;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class PayrollAtmTest
{
    [Test]
    public async Task AtmsOpenBankUiAndRequireControlledMobInRange()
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

        await server.WaitAssertion(() =>
        {
            var entMan = server.ResolveDependency<IEntityManager>();
            var hands = entMan.System<SharedHandsSystem>();
            var ui = entMan.System<SharedUserInterfaceSystem>();
            var payroll = entMan.System<PayrollSystem>();
            var cartridges = entMan.System<PayrollCartridgeSystem>();

            var mobCoords = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            var nearCoords = mobCoords.Offset(new Vector2(0.5f, 0f));
            var farCoords = mobCoords.Offset(new Vector2(5f, 0f));

            foreach (var proto in new[] { "ComputerWallmountBankATM", "ComputerWallmountWithdrawBankATM" })
            {
                var atm = entMan.SpawnEntity(proto, nearCoords);
                var atmNet = entMan.GetNetEntity(atm);

                Assert.That(entMan.HasComponent<BankATMComponent>(atm), Is.True, $"{proto} must be a bank ATM");
                Assert.That(entMan.GetComponent<ActivatableUIComponent>(atm).Key, Is.EqualTo(BankATMUiKey.Key),
                    $"{proto} must open the bank ATM UI");
                Assert.That(ui.HasUi(atm, BankATMUiKey.Key), Is.True, $"{proto} must define the bank ATM interface");
                Assert.That(ui.TryGetInterfaceData(atm, BankATMUiKey.Key, out var data), Is.True);
                Assert.That(data!.ClientType, Is.EqualTo(nameof(BankATMBoundUserInterface)),
                    $"{proto} must use the bank ATM BUI");
                Assert.That(entMan.HasComponent<AccessReaderComponent>(atm), Is.False, $"{proto} must stay public");
                Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(atm).NeedsPower, Is.False,
                    $"{proto} must not be blocked by missing power");
                Assert.That(payroll.HasBankAccess(session, mob, atmNet), Is.True,
                    $"{proto} must accept a controlled living mob in range");
                Assert.That(payroll.CanUseBank(session, mob, atmNet, PayrollAction.Bank), Is.True,
                    $"{proto} must allow opening the bank view");
            }

            var farAtm = entMan.SpawnEntity("ComputerWallmountBankATM", farCoords);
            var farAtmNet = entMan.GetNetEntity(farAtm);
            Assert.That(payroll.HasBankAccess(session, mob, farAtmNet), Is.False,
                "An ATM outside interaction range must be rejected.");
            Assert.That(payroll.CanUseBank(session, mob, farAtmNet, PayrollAction.Bank), Is.False);

            var pda = entMan.SpawnEntity("PassengerPDA", nearCoords);
            var pdaNet = entMan.GetNetEntity(pda);
            Assert.That(hands.TryPickupAnyHand(mob, pda), Is.True, "Test PDA was not picked up.");
            Assert.That(payroll.HasBankAccess(session, mob, pdaNet), Is.False,
                "A PDA without the bank program must not grant bank access.");
            cartridges.Install(pda, manager: false);
            Assert.That(payroll.HasBankAccess(session, mob, pdaNet), Is.True,
                "A held PDA with the bank program must still grant bank access.");
        });

        await pair.CleanReturnAsync();
    }
}
