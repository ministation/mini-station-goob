// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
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

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var system = client.System<PayrollUiSystem>();
            using var bank = new PayrollBankView(system, NetEntity.Invalid);
            using var management = new PayrollManagementView(system, NetEntity.Invalid);
            using var balances = new PayrollBalancesWidget(system);
            foreach (var view in new IPayrollView[] { bank, management, balances })
            {
                var control = (Control) view;
                var children = Descendants(control);
                var size = view == balances ? new Vector2(960, 120) : new Vector2(500, 300);
                view.ApplyState(new PayrollStateEvent(view.Pda, view.View, 12345, 2, 1, true, 75, 1,
                    [new PayrollEmployee(1, "Alexandra Longsurname", "Engineer", 125, false)], ""));
                control.Measure(size);
                control.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
                if (view == management)
                    Assert.That(children.OfType<OptionButton>().Single().SelectedId, Is.EqualTo(125));
                else
                    Assert.That(children.OfType<Label>().Any(l => l.Text == "12345"), Is.True);
                view.Clear();
                Assert.That(children.OfType<Label>().Any(l => l.Text == "12345"), Is.False);
                Assert.That(children.OfType<OptionButton>(), Is.Empty);
            }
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
