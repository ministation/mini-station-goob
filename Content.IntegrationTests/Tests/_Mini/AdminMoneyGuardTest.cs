// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Common.Pirates;
using Content.Server.Administration.Managers;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Materials;
using Content.Server.Station.Systems;
using Content.Server._Mini.Administration;
using Content.Server._Mini.Administration.Commands;
using Content.Server._Mini.Payroll;
using Content.Shared.Administration;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared._Mini.Payroll;
using Moq;
using Robust.Shared.Console;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Placement;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class AdminMoneyGuardTest
{
    [Test]
    public async Task AdminMoneyGuardBlocksMoneySpawnsAndSelfTopUps()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        await PoolManager.WaitUntil(server,
            () => pair.Player is { Status: SessionStatus.InGame, AttachedEntity: not null },
            maxTicks: 600);

        var session = pair.Player!;
        var mob = session.AttachedEntity!.Value;
        var entMan = server.ResolveDependency<IEntityManager>();
        var adminManager = server.ResolveDependency<IAdminManager>();
        var guard = server.System<AdminMoneyGuardSystem>();
        var payroll = server.System<PayrollSystem>();

        // Integration test clients connect as host admins; drop the rights first to test the regular-player path.
        if (adminManager.GetAdminData(session) != null)
        {
            await server.WaitPost(() => adminManager.DeAdmin(session));
            await PoolManager.WaitUntil(server, () => adminManager.GetAdminData(session) == null, maxTicks: 200);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(guard.IsRestrictedAdmin(session), Is.False, "the test player starts without admin rights");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.DepositCredits), Is.False,
                "a regular player is not restricted by the admin top-up guard");
        });

        await server.WaitPost(() =>
        {
            if (adminManager.GetAdminData(session, includeDeAdmin: true) != null)
                adminManager.ReAdmin(session);
            else
                adminManager.PromoteHost(session);
        });
        await PoolManager.WaitUntil(server, () => adminManager.GetAdminData(session) != null, maxTicks: 200);

        await server.WaitAssertion(() =>
        {
            Assert.That(adminManager.HasAdminFlag(session, AdminFlags.Host), Is.True,
                "PromoteHost must grant the Host flag");
            Assert.That(guard.IsRestrictedAdmin(session), Is.False,
                "host admins are allowed to spawn money with admin tools");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.ExchangeCredits), Is.True);
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.ExchangeTelecrystals), Is.True);
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.BankExchangeTelecrystals), Is.True);
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.DepositCredits), Is.False,
                "depositing cash is not a self top-up: the cash is removed from the game");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.DepositTelecrystals), Is.False,
                "depositing TC is not a self top-up: the TC is removed from the game");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.WithdrawCredits), Is.False,
                "withdrawals remain available to admins");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.WithdrawTelecrystals), Is.False);
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.Bank), Is.False);

            Assert.That(guard.IsMoneyPrototype("SpaceCash"), Is.True);
            Assert.That(guard.IsMoneyPrototype("SpaceCashCounterfeit50"), Is.True);
            Assert.That(guard.IsMoneyPrototype("PresentRandomCash"), Is.True, "PresentRandomCash spawns real cash");
            Assert.That(guard.IsMoneyPrototype("SpaceCashExpeditionT1"), Is.True, "expedition cash spawns real cash");
            Assert.That(guard.IsMoneyPrototype("Telecrystal1"), Is.True, "Telecrystal is in-game currency");
            Assert.That(guard.IsMoneyPrototype("PresentRandomCoal"), Is.False);
            Assert.That(guard.IsMoneyPrototype("ClothingBackpackCargo"), Is.False);
            Assert.That(guard.StartingGearHasMoney("VisitorCargoTechAlt"), Is.True);
            Assert.That(guard.StartingGearHasMoney("SyndicateSmugglerSpyGear"), Is.True);
            Assert.That(guard.StartingGearHasMoney("VisitorCargoTech"), Is.False);
        });

        // Host admin: placement and setoutfit money spawns are allowed.
        var hostCash = EntityUid.Invalid;
        var hostOutfitTarget = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var coords = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            hostCash = entMan.SpawnEntity("SpaceCash", coords);
            Assert.That(guard.IsMoney(hostCash), Is.True);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                new[] { new PlacementEntityChange(hostCash, coords) },
                PlacementEventAction.Create,
                session.UserId));
            Assert.That(entMan.IsQueuedForDeletion(hostCash), Is.False,
                "a host admin must be able to spawn money");

            hostOutfitTarget = entMan.SpawnEntity("MobHuman", coords);
            var consoleHost = server.ResolveDependency<IConsoleHost>();
            var shell = new Mock<IConsoleShell>();
            shell.SetupGet(s => s.Player).Returns(session);
            var errors = new List<string>();
            shell.Setup(s => s.WriteError(It.IsAny<string>())).Callback<string>(text => errors.Add(text));
            var args = new[] { entMan.GetNetEntity(hostOutfitTarget).Id.ToString(), "VisitorCargoTechAlt", "false" };
            consoleHost.AvailableCommands["setoutfit"].Execute(shell.Object, $"setoutfit {string.Join(" ", args)}", args);
            Assert.That(errors, Does.Not.Contain(Loc.GetString("admin-money-guard-setoutfit")),
                "a host admin must be able to apply a money outfit");
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(hostCash), Is.False, "host-spawned money must stay in the game");
        });

        // Clear only the Host flag: the same session now represents a regular admin.
        await server.WaitPost(() =>
        {
            var data = adminManager.GetAdminData(session);
            if (data != null)
                data.Flags &= ~AdminFlags.Host;
        });

        var blocked = new List<EntityUid>();
        var allowed = EntityUid.Invalid;
        var blockedOutfitTarget = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            Assert.That(adminManager.HasAdminFlag(session, AdminFlags.Host), Is.False,
                "the Host flag must be cleared for the regular-admin checks");
            Assert.That(guard.IsRestrictedAdmin(session), Is.True,
                "a non-host admin is still restricted by the money guard");

            var coords = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            foreach (var proto in new[]
                     {
                         "SpaceCash", "SpaceCashCounterfeit50", "PresentRandomCash",
                         "SpaceCashExpeditionT1", "Telecrystal1",
                     })
            {
                var uid = entMan.SpawnEntity(proto, coords);
                Assert.That(guard.IsMoney(uid), Is.True, $"{proto} must be detected as money");
                blocked.Add(uid);
                entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                    new[] { new PlacementEntityChange(uid, coords) },
                    PlacementEventAction.Create,
                    session.UserId));
                Assert.That(entMan.IsQueuedForDeletion(uid), Is.True,
                    $"{proto} must be blocked for a non-host admin");
            }

            var backpack = entMan.SpawnEntity("ClothingBackpackCargo", coords);
            var cash = entMan.SpawnEntity("SpaceCash500", coords);
            Assert.That(entMan.System<SharedStorageSystem>().Insert(backpack, cash, out _), Is.True);
            Assert.That(guard.IsMoney(backpack), Is.True, "a container with cash must count as money");
            blocked.Add(backpack);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                new[] { new PlacementEntityChange(backpack, coords) },
                PlacementEventAction.Create,
                session.UserId));
            Assert.That(entMan.IsQueuedForDeletion(backpack), Is.True,
                "a container with cash inside must be blocked for a non-host admin");

            allowed = entMan.SpawnEntity("SheetSteel10", coords);
            Assert.That(guard.IsMoney(allowed), Is.False);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                new[] { new PlacementEntityChange(allowed, coords) },
                PlacementEventAction.Create,
                session.UserId));

            blockedOutfitTarget = entMan.SpawnEntity("MobHuman", coords);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            foreach (var uid in blocked)
                Assert.That(entMan.Deleted(uid), Is.True, $"blocked entity {uid} must be deleted after a tick");
            Assert.That(entMan.Deleted(allowed), Is.False, "non-money entities must stay untouched");
        });

        var cashBefore = 0;
        await server.WaitAssertion(() =>
        {
            cashBefore = entMan.EntityQuery<CashComponent>().Count();
            var consoleHost = server.ResolveDependency<IConsoleHost>();
            var shell = new Mock<IConsoleShell>();
            shell.SetupGet(s => s.Player).Returns(session);
            var errors = new List<string>();
            shell.Setup(s => s.WriteError(It.IsAny<string>())).Callback<string>(text => errors.Add(text));
            var args = new[] { entMan.GetNetEntity(blockedOutfitTarget).Id.ToString(), "VisitorCargoTechAlt", "false" };
            consoleHost.AvailableCommands["setoutfit"].Execute(shell.Object, $"setoutfit {string.Join(" ", args)}", args);
            Assert.That(errors, Does.Contain(Loc.GetString("admin-money-guard-setoutfit")),
                "setoutfit with a money outfit must be rejected for a non-host admin");
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityQuery<CashComponent>().Count(), Is.EqualTo(cashBefore),
                "setoutfit with a money outfit must not spawn cash for a non-host admin");
        });

        await server.WaitAssertion(() =>
        {
            var consoleHost = server.ResolveDependency<IConsoleHost>();
            var shell = new Mock<IConsoleShell>();
            shell.SetupGet(s => s.Player).Returns(session);
            var errors = new List<string>();
            shell.Setup(s => s.WriteError(It.IsAny<string>())).Callback<string>(text => errors.Add(text));
            var selfTargetError = Loc.GetString("admin-money-guard-self-target");

            var cases = new (string Command, string[] Args)[]
            {
                ("antagtokenadd", new[] { session.Name, "5" }),
                ("antagtokenset", new[] { session.Name, "5" }),
                ("antagtokensetsponsor", new[] { session.Name, "2" }),
                ("antagtokensetmonth", new[] { session.Name, "5" }),
                ("dailyrewardsetstreak", new[] { session.Name, "5" }),
                ("dailyrewardsetstreak", new[] { "5" }),
                ("dailyrewardsetlastclaim", new[] { session.Name, "none" }),
                ("dailyrewardsettime", new[] { session.Name, "5" }),
                ("dailyrewardready", new[] { session.Name }),
            };

            foreach (var (command, args) in cases)
            {
                errors.Clear();
                consoleHost.AvailableCommands[command].Execute(shell.Object, $"{command} {string.Join(" ", args)}", args);
                Assert.That(errors, Does.Contain(selfTargetError),
                    $"{command} must reject a self target for an active admin");
            }

            var consoleShell = new Mock<IConsoleShell>();
            Assert.That(DailyRewardCommandHelpers.RejectSelfTarget(consoleShell.Object, session), Is.False,
                "the server console must not be blocked by the self-target guard");
            var otherSession = new Mock<ICommonSession>();
            otherSession.SetupGet(s => s.UserId).Returns(new NetUserId(Guid.NewGuid()));
            Assert.That(DailyRewardCommandHelpers.RejectSelfTarget(shell.Object, otherSession.Object), Is.False,
                "foreign targets must not be blocked by the self-target guard");
        });

        await server.WaitPost(() => adminManager.DeAdmin(session));
        await PoolManager.WaitUntil(server, () => adminManager.GetAdminData(session) == null, maxTicks: 200);
        EntityUid deAdminCash = default;
        EntityUid consoleCash = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.DepositCredits), Is.False,
                "a de-adminned admin may deposit cash");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.ExchangeCredits), Is.False,
                "a de-adminned admin may exchange coins again");
            Assert.That(payroll.IsAdminTopUpDenied(session, PayrollAction.DepositTelecrystals), Is.False);

            var coords = entMan.GetComponent<TransformComponent>(mob).Coordinates;
            deAdminCash = entMan.SpawnEntity("SpaceCash", coords);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                new[] { new PlacementEntityChange(deAdminCash, coords) },
                PlacementEventAction.Create,
                session.UserId));
            Assert.That(entMan.IsQueuedForDeletion(deAdminCash), Is.False,
                "a de-adminned admin must be able to spawn money");

            consoleCash = entMan.SpawnEntity("SpaceCash", coords);
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlacementEntityEvent(
                new[] { new PlacementEntityChange(consoleCash, coords) },
                PlacementEventAction.Create,
                null));
            Assert.That(entMan.IsQueuedForDeletion(consoleCash), Is.False,
                "server console spawns must not be blocked");
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(deAdminCash), Is.False);
            Assert.That(entMan.Deleted(consoleCash), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}

[TestFixture]
public sealed class CounterfeitCashTest
{
    [Test]
    public async Task CounterfeitCashIsRejectedByPayrollCargoAndMachines()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        await server.WaitIdleAsync();

        EntityUid station = default;
        StationBankAccountComponent bank = default!;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid counterfeit = default;
        EntityUid realCash = default;
        EntityUid slotMachine = default;
        EntityUid coinFlipper = default;
        EntityUid siphon = default;
        EntityUid fakeForSiphon = default;
        EntityUid realForSiphon = default;
        EntityUid fakeForSlot = default;
        EntityUid realForSlot = default;
        EntityUid fakeForFlipper = default;
        EntityUid realForFlipper = default;
        EntityUid cashMob = default;
        EntityUid realMob = default;
        EntityUid tcMob = default;
        EntityUid telecrystal = default;
        var cargoAccount = new ProtoId<CargoAccountPrototype>("Cargo");

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var coords = new EntityCoordinates(grid, 0.5f, 0.5f);
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            bank = entMan.EnsureComponent<StationBankAccountComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, grid);
            server.System<CargoSystem>().TrySetBankAccount((station, bank), cargoAccount, 5000);

            console = entMan.SpawnEntity("ComputerCargoOrders", coords);
            actor = entMan.SpawnEntity("MobHuman", coords);
            counterfeit = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            realCash = entMan.SpawnEntity("SpaceCash500", coords);

            slotMachine = entMan.SpawnEntity("SlotMachine", coords);
            coinFlipper = entMan.SpawnEntity("CoinFlipper", coords);
            fakeForSlot = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            realForSlot = entMan.SpawnEntity("SpaceCash500", coords);
            fakeForFlipper = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            realForFlipper = entMan.SpawnEntity("SpaceCash500", coords);

            siphon = entMan.SpawnEntity("DataSiphon", coords);
            fakeForSiphon = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            realForSiphon = entMan.SpawnEntity("SpaceCash100", coords);

            cashMob = entMan.SpawnEntity("MobHuman", coords);
            realMob = entMan.SpawnEntity("MobHuman", coords);
            tcMob = entMan.SpawnEntity("MobHuman", coords);
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var payroll = entMan.System<PayrollSystem>();
            var cargo = server.System<CargoSystem>();
            var stacks = entMan.System<SharedStackSystem>();
            var storage = entMan.System<SharedStorageSystem>();
            var slots = entMan.System<ItemSlotsSystem>();

            int CargoBalance() => cargo.GetBalanceFromAccount((station, bank), cargoAccount);

            Assert.That(entMan.HasComponent<CounterfeitComponent>(counterfeit), Is.True,
                "SpaceCashCounterfeit50 must carry the counterfeit marker");
            Assert.That(entMan.HasComponent<CargoSellBlacklistComponent>(counterfeit), Is.True,
                "counterfeit cash must be blacklisted from cargo pallet sales");

            // Material storage (ore processor/lathes/silo) must not turn counterfeit cash into Credit material.
            var materialStorage = server.System<MaterialStorageSystem>();
            var pricing = server.System<PricingSystem>();
            var storageEntity = entMan.SpawnEntity(null, entMan.GetComponent<TransformComponent>(actor).Coordinates);
            entMan.EnsureComponent<MaterialStorageComponent>(storageEntity);
            var fakeForMaterials = entMan.SpawnEntity("SpaceCashCounterfeit50", entMan.GetComponent<TransformComponent>(actor).Coordinates);
            Assert.That(materialStorage.TryInsertMaterialEntity(actor, fakeForMaterials, storageEntity), Is.False,
                "counterfeit cash must not be accepted as material");
            Assert.That(entMan.GetComponent<MaterialStorageComponent>(storageEntity).Storage, Is.Empty,
                "counterfeit cash must not create Credit material");
            Assert.That(pricing.GetPrice(counterfeit), Is.EqualTo(0d), "counterfeit cash must appraise as worthless");

            // Payroll: counterfeit cash is rejected, real cash is found; only Telecrystal stacks count as TC.
            Assert.That(hands.TryPickupAnyHand(cashMob, counterfeit), Is.True);
            var (fakeDeposit, fakeError) = payroll.FindDepositCash(cashMob);
            Assert.That(fakeDeposit, Is.EqualTo(EntityUid.Invalid), "counterfeit cash must not be selected for deposit");
            Assert.That(fakeError, Is.EqualTo("payroll-counterfeit"));

            var realCoins = entMan.SpawnEntity("SpaceCash500", entMan.GetComponent<TransformComponent>(realMob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(realMob, realCoins), Is.True);
            var (realDeposit, realError) = payroll.FindDepositCash(realMob);
            Assert.That(realDeposit, Is.EqualTo(realCoins));
            Assert.That(realError, Is.Empty);

            var tcCash = entMan.SpawnEntity("SpaceCash500", entMan.GetComponent<TransformComponent>(tcMob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(tcMob, tcCash), Is.True);
            var (noTc, noTcError) = payroll.FindDepositTelecrystals(tcMob);
            Assert.That(noTc, Is.EqualTo(EntityUid.Invalid), "SpaceCash must not count as Telecrystal for TC deposit");
            Assert.That(noTcError, Is.EqualTo("payroll-no-tc"));
            telecrystal = entMan.SpawnEntity("Telecrystal5", entMan.GetComponent<TransformComponent>(tcMob).Coordinates);
            Assert.That(hands.TryPickupAnyHand(tcMob, telecrystal), Is.True);
            var (foundTc, tcError) = payroll.FindDepositTelecrystals(tcMob);
            Assert.That(foundTc, Is.EqualTo(telecrystal));
            Assert.That(tcError, Is.Empty);

            // Cargo console: counterfeit cash does not credit the station, real cash still does.
            var coords = entMan.GetComponent<TransformComponent>(console).Coordinates;
            entMan.EventBus.RaiseLocalEvent(console, new InteractUsingEvent(actor, counterfeit, console, coords));
            Assert.That(CargoBalance(), Is.EqualTo(5000), "counterfeit cash must not increase the cargo account");
            Assert.That(entMan.IsQueuedForDeletion(counterfeit), Is.False, "counterfeit cash must not be consumed");
            entMan.EventBus.RaiseLocalEvent(console, new InteractUsingEvent(actor, realCash, console, coords));
            Assert.That(CargoBalance(), Is.EqualTo(5500), "real cash must still credit the cargo account");
            Assert.That(entMan.IsQueuedForDeletion(realCash), Is.True);

            // Pallet sale helper rejects counterfeit cash but still allows real cash.
            Assert.That(cargo.CanSellOnPallet(counterfeit), Is.False);
            Assert.That(cargo.CanSellOnPallet(realForSiphon), Is.True);

            // Resource siphon rejects counterfeit cash and still accepts real cash.
            var siphonComp = entMan.GetComponent<ResourceSiphonComponent>(siphon);
            var siphonCoords = entMan.GetComponent<TransformComponent>(siphon).Coordinates;
            entMan.EventBus.RaiseLocalEvent(siphon, new InteractUsingEvent(actor, fakeForSiphon, siphon, siphonCoords));
            Assert.That(siphonComp.Credits, Is.EqualTo(0f), "counterfeit cash must not charge the siphon");
            Assert.That(entMan.IsQueuedForDeletion(fakeForSiphon), Is.False);
            entMan.EventBus.RaiseLocalEvent(siphon, new InteractUsingEvent(actor, realForSiphon, siphon, siphonCoords));
            Assert.That(siphonComp.Credits, Is.EqualTo(100f), "real cash must still charge the siphon");
            Assert.That(entMan.IsQueuedForDeletion(realForSiphon), Is.True);

            // Gambling machines reject counterfeit cash in the money slot but accept real cash.
            Assert.That(slots.TryInsert(slotMachine, "money", fakeForSlot, actor), Is.False,
                "slot machine must reject counterfeit cash");
            Assert.That(slots.TryInsert(slotMachine, "money", realForSlot, actor), Is.True,
                "slot machine must still accept real cash");
            Assert.That(slots.TryInsert(coinFlipper, "money", fakeForFlipper, actor), Is.False,
                "coin flipper must reject counterfeit cash");
            Assert.That(slots.TryInsert(coinFlipper, "money", realForFlipper, actor), Is.True,
                "coin flipper must still accept real cash");

            // Real stacks merge with real stacks, counterfeit stacks never merge with real ones.
            var realA = entMan.SpawnEntity("SpaceCash100", coords);
            var realB = entMan.SpawnEntity("SpaceCash500", coords);
            var fakeStack = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            var realAComp = entMan.GetComponent<StackComponent>(realA);
            var realBComp = entMan.GetComponent<StackComponent>(realB);
            var fakeComp = entMan.GetComponent<StackComponent>(fakeStack);
            Assert.That(stacks.TryMergeStacks((realA, realAComp), (realB, realBComp), out var transferred), Is.True,
                "real cash stacks must still merge");
            Assert.That(transferred, Is.EqualTo(100));
            Assert.That(realBComp.Count, Is.EqualTo(600));
            Assert.That(stacks.TryMergeStacks((fakeStack, fakeComp), (realB, realBComp), out transferred), Is.False,
                "counterfeit cash must not merge into a real stack");
            Assert.That(stacks.TryMergeStacks((realB, realBComp), (fakeStack, fakeComp), out transferred), Is.False,
                "real cash must not merge into a counterfeit stack");
            Assert.That(realBComp.Count, Is.EqualTo(600));
            Assert.That(fakeComp.Count, Is.EqualTo(50));

            var fakeB = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            var fakeBComp = entMan.GetComponent<StackComponent>(fakeB);
            Assert.That(stacks.TryMergeStacks((fakeStack, fakeComp), (fakeB, fakeBComp), out transferred), Is.True,
                "counterfeit stacks may still merge with each other");
            Assert.That(transferred, Is.EqualTo(50));
            Assert.That(fakeBComp.StackTypeId.Id, Is.EqualTo("CounterfeitCredit"));
            Assert.That(entMan.HasComponent<CounterfeitComponent>(fakeB), Is.True);

            // Storage auto-merge must keep counterfeit and real stacks separate too.
            var backpack = entMan.SpawnEntity("ClothingBackpackCargo", coords);
            var storedReal = entMan.SpawnEntity("SpaceCash100", coords);
            var storedFake = entMan.SpawnEntity("SpaceCashCounterfeit50", coords);
            Assert.That(storage.Insert(backpack, storedReal, out _), Is.True);
            Assert.That(storage.Insert(backpack, storedFake, out _), Is.True);
            Assert.That(entMan.Deleted(storedFake), Is.False,
                "counterfeit stack must not be absorbed by real cash in storage");
            Assert.That(entMan.GetComponent<StackComponent>(storedReal).Count, Is.EqualTo(100));
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
