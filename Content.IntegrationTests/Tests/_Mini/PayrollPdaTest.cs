// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Client._Mini.Payroll.UI;
using Content.Server.CartridgeLoader;
using Content.Server.Station.Systems;
using Content.Server._Mini.Payroll;
using Content.Shared._Mini.Payroll;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Moq;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class PayrollPdaTest
{
    [Test]
    public async Task PayrollViewsShowAndClearPrivateState()
    {
        static IEnumerable<Control> Descendants(Control root) =>
            root.Children.SelectMany(child => Descendants(child).Prepend(child));

        static void Measure(Control control, Vector2 size)
        {
            control.Measure(size);
            control.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
        }

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var system = client.System<PayrollUiSystem>();
            using var bank = new PayrollBankView(system, NetEntity.Invalid);
            using var management = new PayrollManagementView(system, NetEntity.Invalid);
            using var balances = new PayrollBalancesWidget(system);

            // Station bank: credits only.
            var bankChildren = Descendants(bank);
            bank.ApplyState(new PayrollStateEvent(NetEntity.Invalid, PayrollAction.Bank,
                12345, 0, 1500, false, 100, 1, [], "", 400, 0, 0));
            Measure(bank, new Vector2(534, 330));
            Assert.That(bank.DesiredSize.X, Is.LessThanOrEqualTo(534), "банк должен помещаться в ширину окна КПК");
            Assert.That(bank.DesiredSize.Y, Is.LessThanOrEqualTo(330), "банк должен помещаться в высоту окна КПК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Text == "12345"), Is.True,
                "баланс станции должен показывать кредиты");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BankBadge" &&
                l.Text == Loc.GetString("payroll-bank-station-badge")), Is.True,
                "у станционного банка должен быть бейдж банка станции");
            Assert.That(bankChildren.OfType<CreditIcon>(), Is.Not.Empty,
                "в банке станции должна быть иконка кредита");
            Assert.That(bankChildren.OfType<TelecrystalIcon>(), Is.Empty,
                "в банке станции не должно быть ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-withdraw-telecrystals")), Is.False,
                "в банке станции не должно быть снятия ТК");
            Assert.That(bankChildren.OfType<Button>().Any(b => b.Name == "DepositTelecrystalsButton"), Is.False,
                "в банке станции не должно быть кнопки внесения ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BankCoins"), Is.False,
                "в банке станции не должно быть баланса монеток");
            bank.Clear();
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Text == "12345"), Is.False,
                "очистка должна убрать баланс");
            Assert.That(bankChildren.OfType<CreditIcon>(), Is.Empty,
                "очистка должна убрать иконки валюты");

            // Taipan bank: telecrystals only.
            bank.ApplyState(new PayrollStateEvent(NetEntity.Invalid, PayrollAction.Bank,
                0, 7, 3, true, 100, 2, [], "", 0, 9, 2));
            Measure(bank, new Vector2(534, 330));
            Assert.That(bank.DesiredSize.X, Is.LessThanOrEqualTo(534), "банк должен помещаться в ширину окна КПК");
            Assert.That(bank.DesiredSize.Y, Is.LessThanOrEqualTo(330), "банк должен помещаться в высоту окна КПК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BalanceValue" && l.Text == "7"),
                Is.True, "баланс Тайпана должен показывать ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BankBadge" &&
                l.Text == Loc.GetString("payroll-bank-taipan-badge")), Is.True,
                "у банка Тайпана должен быть бейдж ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BankCoins" &&
                l.Text == Loc.GetString("payroll-bank-coins", ("coins", 9))), Is.True,
                "в банке Тайпана должен показываться баланс монеток");
            Assert.That(bankChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-bank-topup-tc")), Is.True,
                "в банке Тайпана должна быть строка пополнения ТК");
            Assert.That(bankChildren.OfType<Button>().Any(b => b.Name == "TopUpTelecrystalsButton"), Is.True,
                "в банке Тайпана должна быть кнопка пополнения ТК");
            Assert.That(bankChildren.OfType<SpinBox>().Any(s => s.Name == "TopUpTelecrystalsInput"), Is.True,
                "в банке Тайпана должно быть поле количества ТК для пополнения");
            Assert.That(bankChildren.OfType<Button>().Any(b => b.Name == "DepositTelecrystalsButton"), Is.True,
                "в банке Тайпана должна быть кнопка внесения ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-deposit-telecrystals")), Is.True,
                "в банке Тайпана должна быть подпись внесения ТК");
            Assert.That(bankChildren.OfType<TelecrystalIcon>(), Is.Not.Empty,
                "в банке Тайпана должна быть иконка ТК");
            Assert.That(bankChildren.OfType<CreditIcon>(), Is.Empty,
                "в банке Тайпана не должно быть кредитов");
            Assert.That(bankChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-withdraw-credits")), Is.False,
                "в банке Тайпана не должно быть снятия кредитов");
            Assert.That(bankChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-deposit-credits")), Is.False,
                "в банке Тайпана не должно быть внесения наличных");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "TcLimit"), Is.False,
                "в банке Тайпана не должно быть поясняющей подписи лимита ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "RateValue"), Is.False,
                "в банке не должно быть подписи ставки кр/ч");
            bank.Clear();
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Text == "7"), Is.False,
                "очистка должна убрать баланс ТК");
            Assert.That(bankChildren.OfType<Label>().Any(l => l.Name == "BankCoins" && l.Visible), Is.False,
                "очистка должна убрать баланс монеток");
            Assert.That(bankChildren.OfType<TelecrystalIcon>(), Is.Empty,
                "очистка должна убрать иконку ТК");

            // Management: job icon, base and effective rate, counter, dismiss option.
            var managementChildren = Descendants(management);
            management.ApplyState(new PayrollStateEvent(
                NetEntity.Invalid, PayrollAction.Management, 0, 0, 0, false, 100, 3,
                [new PayrollEmployee(1, "Alexandra Longsurname", "Engineer", 75, false, "JobIconStationEngineer", 400)],
                ""));
            Measure(management, new Vector2(534, 330));
            Assert.That(management.DesiredSize.X, Is.LessThanOrEqualTo(534), "управление должно помещаться в ширину окна КПК");
            Assert.That(management.DesiredSize.Y, Is.LessThanOrEqualTo(330), "управление должно помещаться в высоту окна КПК");
            Assert.That(managementChildren.OfType<OptionButton>().Single().SelectedId, Is.EqualTo(75));
            Assert.That(managementChildren.OfType<TextureRect>().Count(t => t.Name == "JobIcon"),
                Is.EqualTo(1), "в строке сотрудника должна быть иконка должности");
            Assert.That(managementChildren.OfType<Label>().Any(l =>
                l.Name == "RateValue" && l.Text == Loc.GetString("payroll-job-rate",
                    ("job", "Engineer"),
                    ("rate", Loc.GetString("payroll-rate-effective", ("base", 400), ("final", 300))))), Is.True,
                "должны показываться должность, базовая и итоговая ставка");
            Assert.That(managementChildren.OfType<Label>().Any(l =>
                l.Text == Loc.GetString("payroll-employees-count", ("count", 1))), Is.True,
                "должен быть счётчик сотрудников");
            management.Clear();
            Assert.That(managementChildren.OfType<OptionButton>(), Is.Empty);
            Assert.That(managementChildren.OfType<TextureRect>().Any(t => t.Name == "JobIcon"), Is.False,
                "очистка должна убрать иконки должностей");
            Assert.That(managementChildren.OfType<Label>().Any(l => l.Text.Contains("400")), Is.False,
                "очистка должна убрать ставки");

            // Shop bank widget: balances and exchange blocks.
            var balancesChildren = Descendants(balances);
            balances.ApplyState(new PayrollStateEvent(NetEntity.Invalid, PayrollAction.Shop,
                12345, 42, 0, false, 0, 0, [], "", 0, 7, 0));
            Measure(balances, new Vector2(960, 480));
            Assert.That(balancesChildren.OfType<Label>().Any(l => l.Name == "CreditsBalance" && l.Text == "12345"),
                Is.True, "карточка кредитов должна показывать баланс");
            Assert.That(balancesChildren.OfType<Label>().Any(l => l.Name == "TelecrystalsBalance" && l.Text == "42"),
                Is.True, "карточка ТК должна показывать баланс");
            Assert.That(balancesChildren.OfType<Label>().Any(l => l.Name == "CoinsBalance" && l.Text == "7"),
                Is.True, "карточка монеток должна показывать баланс");
            Assert.That(balancesChildren.OfType<CreditIcon>(), Is.Not.Empty);
            Assert.That(balancesChildren.OfType<TelecrystalIcon>(), Is.Not.Empty);
            balances.Clear();
            Assert.That(balancesChildren.OfType<Label>().Any(l => l.Text == "12345"), Is.False);
            Assert.That(balancesChildren.OfType<Label>().Any(l => l.Name == "CreditsBalance" && l.Text == "?"), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task IssuedPdasGetPayrollPrograms()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var managerSession = await server.AddDummySession("PayrollManagerTest");
        var crewSession = await server.AddDummySession("PayrollCrewTest");
        await server.WaitIdleAsync();
        var managerMob = EntityUid.Invalid;
        var crewMob = EntityUid.Invalid;
        var ghostSession = new Mock<ICommonSession>();
        var ghostUser = new NetUserId(Guid.NewGuid());
        var ghostMob = EntityUid.Invalid;

        await server.WaitPost(() =>
        {
            var entMan = server.ResolveDependency<IEntityManager>();
            var spawn = entMan.System<StationSpawningSystem>();
            var profile = HumanoidCharacterProfile.Random();
            managerMob = spawn.SpawnPlayerMob(map.GridCoords, "OperatorCentcom", profile, station: null);
            crewMob = spawn.SpawnPlayerMob(map.GridCoords, "CargoTechnician", profile, station: null);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                managerMob, managerSession, "OperatorCentcom", false, false, 1, EntityUid.Invalid, profile));
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                crewMob, crewSession, "CargoTechnician", false, false, 2, EntityUid.Invalid, profile));

            // Ghost-role Central Command staff get their job on MindAddedMessage and attach afterwards.
            ghostMob = spawn.SpawnPlayerMob(map.GridCoords, "ChiefCentcom", profile, station: null);
            var minds = entMan.System<SharedMindSystem>();
            var roles = entMan.System<SharedRoleSystem>();
            var mind = minds.CreateMind(null, "Ghost Chief");
            minds.TransferTo(mind, ghostMob, ghostCheckOverride: true);
            roles.MindAddJobRole(mind.Owner, mind.Comp, true, "ChiefCentcom");
            ghostSession.SetupGet(session => session.UserId).Returns(ghostUser);
            ghostSession.SetupGet(session => session.AttachedEntity).Returns(ghostMob);
            entMan.System<PayrollSystem>().OnGhostHire(new PlayerAttachedEvent(ghostMob, ghostSession.Object));
        });

        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var entMan = server.ResolveDependency<IEntityManager>();
            var inventory = entMan.System<InventorySystem>();
            var loader = entMan.System<CartridgeLoaderSystem>();
            string[] Programs(EntityUid mob)
            {
                Assert.That(inventory.TryGetSlotEntity(mob, "id", out var pda), Is.True, "PDA was not equipped in the ID slot.");
                Assert.That(entMan.HasComponent<PdaComponent>(pda), Is.True, "ID slot does not hold a PDA.");
                return loader.GetInstalled(pda!.Value)
                    .Select(uid => entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID ?? string.Empty)
                    .ToArray();
            }

            Assert.That(Programs(managerMob), Does.Contain(PayrollCartridgeSystem.BankProgram));
            Assert.That(Programs(managerMob), Does.Contain(PayrollCartridgeSystem.ManagementProgram));
            Assert.That(Programs(crewMob), Does.Contain(PayrollCartridgeSystem.BankProgram));
            Assert.That(Programs(crewMob), Does.Not.Contain(PayrollCartridgeSystem.ManagementProgram));
            Assert.That(Programs(ghostMob), Does.Contain(PayrollCartridgeSystem.BankProgram));
            Assert.That(Programs(ghostMob), Does.Contain(PayrollCartridgeSystem.ManagementProgram));
        });

        await pair.CleanReturnAsync();
    }
}
