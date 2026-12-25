// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Pirate.Components;
using Content.Server._NF.Pirate.Systems;
using Content.Server._NF.Security.Components;
using Content.Server.Power.Components;
using Content.Server.Storage.EntitySystems;
using Content.Shared._NF.Contraband;
using Content.Shared._NF.Contraband.BUI;
using Content.Shared._NF.Contraband.Events;
using Content.Shared._Mini.Payroll;
using Content.Shared._NF.Pirate;
using Content.Shared._NF.Pirate.Components;
using Content.Shared._NF.Pirate.Events;
using Content.Shared.Contraband;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Storage.Components;
using Content.Shared.Timing;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF.Pirate;

[TestFixture]
public sealed class PirateBountyTest
{
    private static readonly HashSet<string> BountyItemPrototypes = new()
    {
        "CratePirateBounty",
        "FireExtinguisher",
        "Gyroscope",
    };

    private static int CountDoubloons(IEntityManager entMan, EntityUid gridUid)
    {
        var total = 0;
        var query = entMan.EntityQueryEnumerator<StackComponent, TransformComponent>();
        while (query.MoveNext(out _, out var stack, out var xform))
        {
            if (xform.GridUid == gridUid && stack.StackTypeId.Id == "Doubloon")
                total += stack.Count;
        }
        return total;
    }

    private static HashSet<EntityUid> GridEntitiesOfPrototype(IEntityManager entMan, EntityUid gridUid, HashSet<string> prototypes)
    {
        var result = new HashSet<EntityUid>();
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.GridUid == gridUid && meta.EntityPrototype?.ID is { } id && prototypes.Contains(id))
                result.Add(uid);
        }
        return result;
    }

    [Test]
    public async Task PirateBountiesAcceptAndRedeemForDoubloons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var xformSystem = server.System<SharedTransformSystem>();
        var uiSystem = server.System<SharedUserInterfaceSystem>();
        var storageSystem = server.System<EntityStorageSystem>();
        var bountySystem = server.System<PirateBountySystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var map = await pair.CreateTestMap();

        EntityUid gridUid = default;
        EntityUid console = default;
        EntityUid redemption = default;
        EntityUid pallet = default;
        EntityUid mob = default;
        SectorPirateBountyDatabaseComponent db = default!;

        await server.WaitPost(() =>
        {
            gridUid = map.Grid.Owner;
            for (var x = 0; x <= 5; x++)
                mapSystem.SetTile(gridUid, map.Grid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));

            // Keep the database empty until the test seeds it, even if MapInit fires late.
            db = entMan.EnsureComponent<SectorPirateBountyDatabaseComponent>(gridUid);
            db.Bounties.Clear();
            db.MaxBounties = 0;

            console = entMan.SpawnEntity("ComputerPirateBounty", new EntityCoordinates(gridUid, 1.5f, 0.5f));
            redemption = entMan.SpawnEntity("ComputerPirateBountyRedemption", new EntityCoordinates(gridUid, 0.5f, 0.5f));
            pallet = entMan.SpawnEntity("ContrabandPalletPirate", new EntityCoordinates(gridUid, 2.5f, 0.5f));
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(gridUid, 3.5f, 0.5f));
        });

        string crateBountyId = string.Empty;
        string gyroBountyId = string.Empty;
        var crateAdded = false;
        var gyroAdded = false;

        await server.WaitAssertion(() =>
        {
            db.Bounties.Clear();
            db.MaxBounties = 2;
            db.TotalBounties = 0;
            db.NextSkipTime = TimeSpan.Zero;

            crateAdded = bountySystem.TryAddPirateBounty(gridUid, "PirateBountyExtinguisher", db);
            gyroAdded = bountySystem.TryAddPirateBounty(gridUid, "PirateBountyGyro", db);
            Assert.Multiple(() =>
            {
                Assert.That(crateAdded, Is.True, "The crate bounty must be added to the database");
                Assert.That(gyroAdded, Is.True, "The loose-object bounty must be added to the database");
            });

            // The console exposes the active bounties when opened.
            crateBountyId = db.Bounties.Single(b => b.Bounty.Id == "PirateBountyExtinguisher").Id;
            gyroBountyId = db.Bounties.Single(b => b.Bounty.Id == "PirateBountyGyro").Id;

            entMan.EventBus.RaiseLocalEvent(console, new BoundUIOpenedEvent(PirateConsoleUiKey.Bounty, console, mob));
            Assert.That(uiSystem.TryGetUiState<PirateBountyConsoleState>(console, PirateConsoleUiKey.Bounty, out var state), Is.True,
                "Opening the bounty console must publish a UI state");
            Assert.That(state!.Bounties.Select(b => b.Id), Is.EquivalentTo(new[] { crateBountyId, gyroBountyId }));
            Assert.That(state.Bounties.All(b => !b.Accepted), Is.True);
        });

        EntityUid chestUid = default;
        EntityUid manifestUid = default;

        // Accept the chest bounty: a labelled chest spawns.
        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new PirateBountyAcceptMessage(crateBountyId) { Actor = mob });

            Assert.That(db.Bounties.Single(b => b.Id == crateBountyId).Accepted, Is.True,
                "Accepting a bounty must mark it accepted");

            var chests = GridEntitiesOfPrototype(entMan, gridUid, new HashSet<string> { "CratePirateBounty" });
            Assert.That(chests, Has.Count.EqualTo(1), "Accepting a chest bounty must spawn exactly one chest");
            chestUid = chests.Single();

            var label = entMan.GetComponent<PirateBountyLabelComponent>(chestUid);
            Assert.That(label.Id, Is.EqualTo(crateBountyId), "The spawned chest must carry the accepted bounty id");
            var meta = entMan.GetComponent<MetaDataComponent>(chestUid);
            Assert.That(meta.EntityName, Does.Contain(crateBountyId));
            Assert.That(meta.EntityDescription,
                Does.Contain(Loc.GetString("pirate-bounty-item-extinguisher")).And.Contain("2 DB"));

            for (var i = 0; i < 4; i++)
            {
                var ext = entMan.SpawnEntity("FireExtinguisher", new EntityCoordinates(gridUid, 4.5f, 0.5f));
                Assert.That(storageSystem.Insert(ext, chestUid), Is.True, "Fire extinguishers must fit into the bounty chest");
            }
        });

        // Accept the loose-object bounty: a paper manifest spawns, no chest.
        await server.WaitAssertion(() =>
        {
            entMan.GetComponent<PirateBountyConsoleComponent>(console).NextPrintTime = TimeSpan.Zero;
            entMan.EventBus.RaiseLocalEvent(console, new PirateBountyAcceptMessage(gyroBountyId) { Actor = mob });

            Assert.That(db.Bounties.Single(b => b.Id == gyroBountyId).Accepted, Is.True);
            var chests = GridEntitiesOfPrototype(entMan, gridUid, new HashSet<string> { "CratePirateBounty" });
            Assert.That(chests, Has.Count.EqualTo(1), "A loose-object bounty must not spawn another chest");

            var manifests = GridEntitiesOfPrototype(entMan, gridUid, new HashSet<string> { "PaperPirateBountyManifest" });
            Assert.That(manifests, Has.Count.EqualTo(1), "A loose-object bounty must print a paper manifest");
            manifestUid = manifests.Single();
            var paper = entMan.GetComponent<PaperComponent>(manifestUid);
            Assert.That(paper.Content,
                Does.Contain(Loc.GetString("pirate-bounty-item-gyro")).And.Contain("4 DB"));
        });

        // Put the filled chest and two unanchored gyroscopes on the pallet, then redeem both bounties.
        await server.WaitAssertion(() =>
        {
            xformSystem.SetCoordinates(chestUid, new EntityCoordinates(gridUid, 2.5f, 0.5f));

            for (var i = 0; i < 2; i++)
            {
                var gyro = entMan.SpawnEntity("Gyroscope", new EntityCoordinates(gridUid, 2.5f, 0.5f));
                xformSystem.Unanchor(gyro, entMan.GetComponent<TransformComponent>(gyro));
            }

            // The redemption console has a short cooldown; make sure it cannot block the test.
            var redemptionComp = entMan.GetComponent<PirateBountyRedemptionConsoleComponent>(redemption);
            redemptionComp.LastRedeemAttempt = TimeSpan.FromSeconds(-10);

            entMan.EventBus.RaiseLocalEvent(redemption, new PirateBountyRedemptionMessage { Actor = mob });

            Assert.Multiple(() =>
            {
                Assert.That(db.Bounties.Any(b => b.Id == crateBountyId || b.Id == gyroBountyId), Is.False,
                    "Redeemed bounties must be removed from the database");
                Assert.That(db.Bounties, Has.Count.EqualTo(2), "The database must be refilled after redemption");
                Assert.That(db.Bounties.All(b => !b.Accepted), Is.True);
                Assert.That(GridEntitiesOfPrototype(entMan, gridUid, BountyItemPrototypes), Is.Empty,
                    "Redeeming must consume the chest, extinguishers and gyroscopes");
                Assert.That(CountDoubloons(entMan, gridUid), Is.EqualTo(6),
                    "Redeeming the 2 DB chest bounty and the 4 DB loose bounty must pay 6 doubloons");
            });

            Assert.That(uiSystem.TryGetUiState<PirateBountyConsoleState>(console, PirateConsoleUiKey.Bounty, out var state), Is.True);
            Assert.That(state!.Bounties.Any(b => b.Id == crateBountyId || b.Id == gyroBountyId), Is.False,
                "Redeemed bounties must disappear from the console state");
            Assert.That(state.Bounties, Has.Count.EqualTo(2));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PlunderExchangeSellsContrabandForDoubloons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var uiSystem = server.System<SharedUserInterfaceSystem>();
        var useDelay = server.System<UseDelaySystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var map = await pair.CreateTestMap();

        EntityUid gridUid = default;
        EntityUid console = default;
        EntityUid pallet = default;
        EntityUid atm = default;
        EntityUid tool = default;
        EntityUid mob = default;
        EntityUid contraband = default;
        EntityUid steel = default;

        await server.WaitPost(() =>
        {
            gridUid = map.Grid.Owner;
            for (var x = 0; x <= 6; x++)
                mapSystem.SetTile(gridUid, map.Grid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));

            console = entMan.SpawnEntity("ComputerContrabandPalletConsolePirate", new EntityCoordinates(gridUid, 1.5f, 0.5f));
            pallet = entMan.SpawnEntity("ContrabandPalletPirate", new EntityCoordinates(gridUid, 2.5f, 0.5f));
            atm = entMan.SpawnEntity("ComputerWallmountBlackMarketBankATM", new EntityCoordinates(gridUid, 3.5f, 0.5f));
            tool = entMan.SpawnEntity("ContrabandAppraisalToolPirate", new EntityCoordinates(gridUid, 0.5f, 0.5f));
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(gridUid, 4.5f, 0.5f));

            // SyndiHypo inherits BaseSyndicateContraband and is therefore redeemable for 2 doubloons.
            // Keep the two items apart so physics does not push them off the pallet before the sale.
            contraband = entMan.SpawnEntity("SyndiHypo", new EntityCoordinates(gridUid, 2.2f, 0.5f));
            // A non-contraband item on the pallet must be ignored.
            steel = entMan.SpawnEntity("SheetSteel1", new EntityCoordinates(gridUid, 2.8f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
            var contrabandComp = entMan.GetComponent<ContrabandComponent>(contraband);
            Assert.That(contrabandComp.TurnInValues.Single(kv => kv.Key.Id == "Doubloon").Value, Is.EqualTo(2),
                "Syndicate contraband must carry a 2 doubloon turn-in value");

            var gun = entMan.GetComponent<ContrabandPriceGunComponent>(tool);
            Assert.That(gun.Currency.Id, Is.EqualTo("Doubloon"));
            Assert.That(gun.LocStringPrefix, Is.EqualTo("pirate-"));

            Assert.That(entMan.HasComponent<BankATMComponent>(atm), Is.True,
                "The black market ATM must reuse Mini's payroll bank terminal");
            Assert.That(entMan.GetComponent<ActivatableUIComponent>(atm).Key, Is.EqualTo(BankATMUiKey.Key));
            Assert.That(entMan.GetComponent<ApcPowerReceiverComponent>(atm).NeedsPower, Is.False,
                "The black market ATM must stay usable without APC power like the lodge ATM");

            // Appraise: only the contraband item counts, valued at 2 DB.
            entMan.EventBus.RaiseLocalEvent(console,
                new BoundUIOpenedEvent(ContrabandPalletConsoleUiKey.Contraband, console, mob));
            Assert.That(uiSystem.TryGetUiState<ContrabandPalletConsoleInterfaceState>(console,
                ContrabandPalletConsoleUiKey.Contraband, out var state), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(state!.Enabled, Is.True);
                Assert.That(state.Count, Is.EqualTo(1), "Only contraband on the pallet must be counted");
                Assert.That(state.Appraisal, Is.EqualTo(2), "The contraband appraisal must use TurnInValues");
            });

            // The pirate appraisal tool must scan the contraband item and go on cooldown.
            UseDelayComponent? useDelayComp = entMan.GetComponent<UseDelayComponent>(tool);
            var interact = new AfterInteractEvent(mob, tool, contraband,
                new EntityCoordinates(gridUid, 2.5f, 0.5f), true);
            entMan.EventBus.RaiseLocalEvent(tool, interact);
            Assert.That(interact.Handled, Is.True, "Scanning contraband must be handled by the appraisal tool");
            Assert.That(useDelay.IsDelayed((tool, useDelayComp)), Is.True, "Scanning must start the use delay");
        });

        EntityUid soldItem = default;
        EntityUid keptItem = default;
        await server.WaitPost(() =>
        {
            soldItem = contraband;
            keptItem = steel;
            entMan.EventBus.RaiseLocalEvent(console, new ContrabandPalletSellMessage { Actor = mob });
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(soldItem), Is.False, "Sold contraband must be consumed");
            Assert.That(entMan.EntityExists(keptItem), Is.True, "Non-contraband on the pallet must not be sold");
            Assert.That(CountDoubloons(entMan, gridUid), Is.EqualTo(2),
                "Selling 2 DB worth of contraband must pay 2 doubloons");

            Assert.That(uiSystem.TryGetUiState<ContrabandPalletConsoleInterfaceState>(console,
                ContrabandPalletConsoleUiKey.Contraband, out var state), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(state!.Enabled, Is.True);
                Assert.That(state.Count, Is.EqualTo(0), "The pallet must be empty after the sale");
                Assert.That(state.Appraisal, Is.EqualTo(0));
            });
        });

        await pair.CleanReturnAsync();
    }
}
