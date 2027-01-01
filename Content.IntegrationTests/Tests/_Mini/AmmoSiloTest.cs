// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Power.Components;
using Content.Server.Weapons.Ranged.Systems;
using Content.Client.Shuttles.UI;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// A powered ammo silo refills matching anchored shuttle turrets on its own grid
/// from its storage, one item per turret, and does not waste ammo on full or out-of-range turrets.
/// </summary>
[TestFixture]
public sealed class AmmoSiloTest
{
    private static void DepleteTurret(IEntityManager entMan, GunSystem gun, EntityUid turret, int count)
    {
        var provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(turret);
        gun.UpdateBasicEntityAmmoCount((turret, provider), count);
        // Stop autonomous turret recharge so only the silo can refill it during the test.
        entMan.GetComponent<RechargeBasicEntityAmmoComponent>(turret).NextCharge = null;
    }

    [Test]
    public async Task PoweredSiloRefillsMatchingTurretsOnItsGridOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var gun = server.System<GunSystem>();
        var batteries = server.System<SharedBatterySystem>();
        var storage = server.System<SharedStorageSystem>();
        var materialStorage = server.System<SharedMaterialStorageSystem>();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();

        EntityUid silo = default;
        EntityUid mg1 = default;
        EntityUid mg2 = default;
        EntityUid laser = default;
        EntityUid mgUnanchored = default;
        EntityUid mgOtherGrid = default;
        EntityUid plasma = default;
        EntityUid mgAmmo1 = default;
        EntityUid mgAmmo2 = default;
        EntityUid unrelatedAmmo = default;
        EntityUid extraMgAmmo = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = map.Grid.Comp;
            for (var x = 0; x <= 5; x++)
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);

            silo = entMan.SpawnEntity("MiniShuttleAmmoSilo", new EntityCoordinates(grid, 0.5f, 0.5f));
            xform.AnchorEntity(silo);
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(silo);
            receiver.NeedsPower = false;
            receiver.Powered = true;

            // Two machine guns of the same family and one laser turret of another family.
            mg1 = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 1.5f, 0.5f));
            xform.AnchorEntity(mg1);
            mg2 = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 2.5f, 0.5f));
            xform.AnchorEntity(mg2);
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(grid, 3.5f, 0.5f));
            xform.AnchorEntity(laser);
            plasma = entMan.SpawnEntity("MiniShuttlePlasma", new EntityCoordinates(grid, 5.5f, 0.5f));
            xform.AnchorEntity(plasma);

            // An unanchored turret on the silo grid must not be fed.
            mgUnanchored = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 4.5f, 0.5f));
            xform.Unanchor(mgUnanchored);

            // A turret on a separate grid of the same map must not be fed either.
            var secondGrid = maps.CreateGridEntity(map.MapId);
            for (var x = 0; x <= 1; x++)
                maps.SetTile(secondGrid, new Vector2i(x, 0), map.Tile.Tile);
            mgOtherGrid = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(secondGrid.Owner, 0.5f, 0.5f));
            xform.AnchorEntity(mgOtherGrid);
        });
        await server.WaitRunTicks(2);

        // Phase 1: two matching items and one unrelated item refill two emptied machine guns.
        await server.WaitAssertion(() =>
        {
            var siloGrid = entMan.GetComponent<TransformComponent>(silo).GridUid;
            Assert.Multiple(() =>
            {
                Assert.That(siloGrid, Is.Not.Null, "silo must be anchored on a grid");
                Assert.That(entMan.GetComponent<TransformComponent>(mg1).Anchored, Is.True,
                    "test machine gun must be anchored");
                Assert.That(entMan.GetComponent<TransformComponent>(mgUnanchored).Anchored, Is.False,
                    "test turret must be unanchored");
                Assert.That(entMan.GetComponent<TransformComponent>(mgOtherGrid).Anchored, Is.True,
                    "test turret on the other grid must be anchored");
                Assert.That(entMan.GetComponent<TransformComponent>(mgOtherGrid).GridUid, Is.Not.EqualTo(siloGrid),
                    "test turret must be on another grid");
            });

            DepleteTurret(entMan, gun, mg1, 0);
            DepleteTurret(entMan, gun, mg2, 0);
            DepleteTurret(entMan, gun, mgUnanchored, 0);
            DepleteTurret(entMan, gun, mgOtherGrid, 0);
            batteries.SetCharge((laser, entMan.GetComponent<BatteryComponent>(laser)), 500f);

            mgAmmo1 = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", map.GridCoords);
            mgAmmo2 = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", map.GridCoords);
            unrelatedAmmo = entMan.SpawnEntity("MiniShuttleAutocannonAmmo", map.GridCoords);
            Assert.Multiple(() =>
            {
                Assert.That(storage.Insert(silo, mgAmmo1, out _), Is.True, "machine gun ammo must fit into the silo");
                Assert.That(storage.Insert(silo, mgAmmo2, out _), Is.True, "second machine gun ammo must fit into the silo");
                Assert.That(storage.Insert(silo, unrelatedAmmo, out _), Is.True, "unrelated ammo must fit into the silo");
            });
        });

        // The silo refills once per second; tick past the interval.
        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            var mg1Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg1);
            var mg2Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg2);
            var looseProvider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mgUnanchored);
            var otherProvider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mgOtherGrid);
            var laserBattery = entMan.GetComponent<BatteryComponent>(laser);

            Assert.Multiple(() =>
            {
                Assert.That(mg1Provider.Count, Is.EqualTo(mg1Provider.Capacity), "first machine gun must be refilled");
                Assert.That(mg2Provider.Count, Is.EqualTo(mg2Provider.Capacity), "second machine gun must be refilled");
                Assert.That(entMan.Deleted(mgAmmo1), Is.True, "first matching ammo item must be consumed");
                Assert.That(entMan.Deleted(mgAmmo2), Is.True, "second matching ammo item must be consumed");
                Assert.That(entMan.Deleted(unrelatedAmmo), Is.False, "unrelated ammo must not be consumed");
                Assert.That(storageComp.Container.Contains(unrelatedAmmo), Is.True, "unrelated ammo must stay in storage");
                Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(500f),
                    "a laser turret must not take machine gun or autocannon ammo");
                Assert.That(looseProvider.Count, Is.EqualTo(0), "unanchored turret must not be refilled");
                Assert.That(otherProvider.Count, Is.EqualTo(0), "turret on another grid must not be refilled");
            });

            // Phase 2: a spare matching item (an extracted full belt) must stay in storage while every matching turret is full.
            extraMgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", map.GridCoords);
            entMan.GetComponent<ShuttleTurretAmmoComponent>(extraMgAmmo).AmmoCount = 500;
            Assert.That(storage.Insert(silo, extraMgAmmo, out _), Is.True, "spare machine gun ammo must fit into the silo");
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            var mg1Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg1);
            var mg2Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg2);
            var looseProvider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mgUnanchored);
            var otherProvider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mgOtherGrid);

            Assert.Multiple(() =>
            {
                Assert.That(entMan.Deleted(extraMgAmmo), Is.False, "spare matching ammo must not be consumed on full turrets");
                Assert.That(storageComp.Container.Contains(extraMgAmmo), Is.True, "spare matching ammo must stay in storage");
                Assert.That(entMan.Deleted(unrelatedAmmo), Is.False, "unrelated ammo must still be in storage");
                Assert.That(mg1Provider.Count, Is.EqualTo(mg1Provider.Capacity));
                Assert.That(mg2Provider.Count, Is.EqualTo(mg2Provider.Capacity));
                Assert.That(looseProvider.Count, Is.EqualTo(0), "spare ammo must not reach an unanchored turret");
                Assert.That(otherProvider.Count, Is.EqualTo(0), "spare ammo must not reach a turret on another grid");
            });

            // Phase 3: without power the silo must not refill or consume anything.
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(silo);
            receiver.Powered = false;
            receiver.NeedsPower = true;
            DepleteTurret(entMan, gun, mg1, 0);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            var mg1Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg1);
            Assert.Multiple(() =>
            {
                Assert.That(mg1Provider.Count, Is.EqualTo(0), "unpowered silo must not refill turrets");
                Assert.That(entMan.Deleted(extraMgAmmo), Is.False, "unpowered silo must not consume ammo");
                Assert.That(storageComp.Container.Contains(extraMgAmmo), Is.True, "unpowered silo must keep its ammo");
            });

            // Phase 4: powered again, a partially used ammo item tops up only the missing rounds and keeps the rest.
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(silo);
            receiver.Powered = true;
            receiver.NeedsPower = false;
            entMan.GetComponent<ShuttleTurretAmmoComponent>(extraMgAmmo).AmmoCount = 20;
            DepleteTurret(entMan, gun, mg1, (mg1Provider.Capacity ?? 0) - 10);
        });

        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));

        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            var mg1Provider = entMan.GetComponent<BasicEntityAmmoProviderComponent>(mg1);
            var spare = entMan.GetComponent<ShuttleTurretAmmoComponent>(extraMgAmmo);
            Assert.Multiple(() =>
            {
                Assert.That(mg1Provider.Count, Is.EqualTo(mg1Provider.Capacity), "partially emptied turret must be topped up");
                Assert.That(entMan.Deleted(extraMgAmmo), Is.False, "partially used ammo item must stay in storage");
                Assert.That(storageComp.Container.Contains(extraMgAmmo), Is.True);
                Assert.That(spare.AmmoCount, Is.EqualTo(10), "unused rounds must remain on the stored ammo item");
            });

            // Phase 5: plasma sheets feed the plasma cannon through the same silo.
            var plasmaStorage = entMan.GetComponent<MaterialStorageComponent>(plasma);
            Assert.That(plasmaStorage.Storage["Plasma"], Is.EqualTo(3000), "plasma cannon starts full");
            Assert.That(materialStorage.TryChangeMaterialAmount(plasma, "Plasma", -100, plasmaStorage), Is.True);
        });

        EntityUid plasmaSheet = default;
        await server.WaitAssertion(() =>
        {
            plasmaSheet = entMan.SpawnEntity("SheetPlasma1", map.GridCoords);
            Assert.That(storage.Insert(silo, plasmaSheet, out _), Is.True, "a plasma sheet must fit into the silo");
        });
        await server.WaitRunTicks(90);
        await server.WaitAssertion(() =>
        {
            var plasmaStorage = entMan.GetComponent<MaterialStorageComponent>(plasma);
            Assert.Multiple(() =>
            {
                Assert.That(plasmaStorage.Storage["Plasma"], Is.EqualTo(3000),
                    "a plasma sheet must top up the plasma cannon by 100 plasma");
                Assert.That(entMan.Deleted(plasmaSheet), Is.True, "the used plasma sheet must be consumed");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AmmoSiloUsesSiloWindowAndAcceptsAmmoUse()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = server.System<SharedUserInterfaceSystem>();
        var hands = server.System<SharedHandsSystem>();
        EntityUid silo = default;
        EntityUid actor = default;
        EntityUid turret = default;
        EntityUid ammo = default;

        await server.WaitPost(() =>
        {
            silo = entMan.SpawnEntity("MiniShuttleAmmoSilo", map.GridCoords);
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(silo);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            turret = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StorageComponent>(silo).OpenOnActivate, Is.False,
                "the old storage grid must no longer open on activate");
            entMan.EventBus.RaiseLocalEvent(silo, new ActivateInWorldEvent(actor, silo, true), true);
            Assert.That(ui.IsUiOpen(silo, ShuttleAmmoSiloUiKey.Key, actor), Is.True,
                "activating the powered silo must open the silo window");
            Assert.That(ui.TryGetUiState<ShuttleAmmoSiloBuiState>(silo, ShuttleAmmoSiloUiKey.Key, out var state), Is.True,
                "the silo window must receive its state");
            Assert.That(state!.Items, Is.Empty, "a new silo has no stored ammo");
            Assert.That(state.Turrets, Has.Count.EqualTo(1), "the window must list the turret on the silo grid");
            Assert.That(state.Turrets[0], Does.Contain("500"), "the turret entry must show its ammo count");

            ammo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(actor, ammo), Is.True, "test ammo must be picked up");
            entMan.EventBus.RaiseLocalEvent(silo,
                new InteractUsingEvent(actor, ammo, silo, entMan.GetComponent<TransformComponent>(silo).Coordinates), true);
            Assert.That(entMan.GetComponent<StorageComponent>(silo).Container.Contains(ammo), Is.True,
                "using ammo on the silo must load it");
            Assert.That(ui.TryGetUiState<ShuttleAmmoSiloBuiState>(silo, ShuttleAmmoSiloUiKey.Key, out state), Is.True);
            Assert.That(state!.Items, Has.Count.EqualTo(1), "the loaded box must appear in the window");
            Assert.That(state.Items[0].Proto, Is.EqualTo("MiniShuttleMachineGunAmmo"));
            Assert.That(state.Items[0].Detail, Does.Contain("500"));

            entMan.EventBus.RaiseLocalEvent(silo,
                new ShuttleAmmoSiloEjectMessage(entMan.GetNetEntity(ammo)) { Actor = actor }, true);
            Assert.That(entMan.GetComponent<StorageComponent>(silo).Container.Contains(ammo), Is.False,
                "the Take button must remove ammo from the silo");
            Assert.That(hands.IsHolding(actor, ammo), Is.True, "ejected ammo must go to the actor's hand");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AmmoSiloAcceptsGrenadeCartridgesAndLoadsGrenadeTurret()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var ui = server.System<SharedUserInterfaceSystem>();
        var hands = server.System<SharedHandsSystem>();
        var gun = server.System<GunSystem>();
        var slots = server.System<ItemSlotsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        EntityUid silo = default;
        EntityUid actor = default;
        EntityUid turret = default;
        EntityUid cartridge = default;
        EntityUid spare = default;
        EntityUid empty = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = map.Grid.Comp;
            for (var x = 0; x <= 2; x++)
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);

            silo = entMan.SpawnEntity("MiniShuttleAmmoSilo", map.GridCoords);
            xform.AnchorEntity(silo);
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(silo);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            turret = entMan.SpawnEntity("MiniShuttleGrenade", new EntityCoordinates(map.Grid.Owner, 1.5f, 0.5f));
            xform.AnchorEntity(turret);
            actor = entMan.SpawnEntity("MobHuman", map.GridCoords);
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(silo, new ActivateInWorldEvent(actor, silo, true), true);
            var siloGrid = entMan.GetComponent<TransformComponent>(silo).GridUid;
            var turretXform = entMan.GetComponent<TransformComponent>(turret);
            Assert.Multiple(() =>
            {
                Assert.That(turretXform.Anchored, Is.True, "the grenade launcher must be anchored on the silo grid");
                Assert.That(turretXform.GridUid, Is.EqualTo(siloGrid), "the grenade launcher must be on the silo grid");
                Assert.That(gun.GetMagazineEntity(turret), Is.Not.Null,
                    "the grenade launcher must start with a cartridge");
            });

            cartridge = entMan.SpawnEntity("MagazineGrenadeBlast", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(actor, cartridge), Is.True, "the test cartridge must be picked up");
            entMan.EventBus.RaiseLocalEvent(silo,
                new InteractUsingEvent(actor, cartridge, silo, entMan.GetComponent<TransformComponent>(silo).Coordinates), true);
            Assert.That(entMan.GetComponent<StorageComponent>(silo).Container.Contains(cartridge), Is.True,
                "using a grenade cartridge on the silo must load it");
            Assert.That(ui.TryGetUiState<ShuttleAmmoSiloBuiState>(silo, ShuttleAmmoSiloUiKey.Key, out var state), Is.True,
                "loading a grenade cartridge must update the silo window");
            var entry = state!.Items.Find(x => x.Proto == "MagazineGrenadeBlast");
            Assert.Multiple(() =>
            {
                Assert.That(entry, Is.Not.Null, "the stored grenade cartridge must appear in the silo window");
                Assert.That(entry!.Detail, Does.Contain("4"), "the stored cartridge must show its grenade count");
            });
        });

        // A filled cartridge already in the launcher refills itself, so the silo keeps the stored one.
        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<StorageComponent>(silo).Container.Contains(cartridge), Is.True,
                "a cartridge must stay stored while the launcher already has a working cartridge");
        });

        // Once the launcher's slot is empty, the silo loads a stored cartridge.
        await server.WaitAssertion(() =>
        {
            Assert.That(slots.TryEject(turret, SharedGunSystem.MagazineSlot, null, out _, doAfter: false), Is.True,
                "the launcher cartridge must eject");
            spare = entMan.SpawnEntity("MagazineGrenadeEMP", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(actor, spare), Is.True, "the spare cartridge must be picked up");
            entMan.EventBus.RaiseLocalEvent(silo,
                new InteractUsingEvent(actor, spare, silo, entMan.GetComponent<TransformComponent>(silo).Coordinates), true);
            Assert.That(entMan.GetComponent<StorageComponent>(silo).Container.Contains(spare), Is.True,
                "a second grenade cartridge must fit into the silo");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            Assert.Multiple(() =>
            {
                Assert.That(gun.GetMagazineEntity(turret), Is.EqualTo(cartridge),
                    "the silo must load the first stored grenade cartridge into the empty launcher");
                Assert.That(storageComp.Container.Contains(cartridge), Is.False,
                    "the loaded cartridge must leave the silo storage");
                Assert.That(storageComp.Container.Contains(spare), Is.True,
                    "the spare cartridge must stay stored while the launcher is loaded");
            });
        });

        // An empty cartridge cannot refill itself, so the silo swaps it for the next stored one.
        await server.WaitAssertion(() =>
        {
            Assert.That(slots.TryEject(turret, SharedGunSystem.MagazineSlot, null, out _, doAfter: false), Is.True,
                "the loaded cartridge must eject");
            empty = entMan.SpawnEntity("MagazineGrenadeEmpty", map.GridCoords);
            Assert.That(slots.TryInsert(turret, SharedGunSystem.MagazineSlot, empty, null), Is.True,
                "an empty cartridge must fit into the launcher");
        });
        await server.WaitRunTicks(pair.SecondsToTicks(1.5f));
        await server.WaitAssertion(() =>
        {
            var storageComp = entMan.GetComponent<StorageComponent>(silo);
            Assert.Multiple(() =>
            {
                Assert.That(gun.GetMagazineEntity(turret), Is.EqualTo(spare),
                    "the silo must replace an empty cartridge with the next stored one");
                Assert.That(entMan.Deleted(empty), Is.True, "the empty cartridge must be deleted");
                Assert.That(storageComp.Container.Contains(spare), Is.False,
                    "the loaded spare cartridge must leave the silo storage");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AmmoSiloWindowBuildsTurretAndAmmoRows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        await pair.Client.WaitAssertion(() =>
        {
            using var menu = new ShuttleAmmoSiloMenu();
            menu.Update(new ShuttleAmmoSiloBuiState(
                new List<ShuttleAmmoSiloItemEntry>
                {
                    new(default, "MiniShuttleMachineGunAmmo", "machine gun ammo", "Rounds: 500"),
                },
                new List<string> { "machine gun: 500 / 500" }));

            var turrets = menu.FindControl<ItemList>("TurretList");
            var ammo = menu.FindControl<BoxContainer>("AmmoList");
            Assert.Multiple(() =>
            {
                Assert.That(turrets, Is.Not.Null, "silo window must have a turret list");
                Assert.That(turrets!.Count, Is.EqualTo(1), "silo window must show the turret row");
                Assert.That(ammo, Is.Not.Null, "silo window must have an ammo list");
                Assert.That(ammo!.ChildCount, Is.EqualTo(1), "silo window must show one stored ammo row");
            });

            menu.Update(new ShuttleAmmoSiloBuiState(new List<ShuttleAmmoSiloItemEntry>(), new List<string>()));
            Assert.Multiple(() =>
            {
                Assert.That(turrets.Count, Is.Zero, "empty turret list must clear its rows");
                Assert.That(ammo.ChildCount, Is.EqualTo(1), "empty ammo list must show the empty placeholder");
            });
        });

        await pair.CleanReturnAsync();
    }
}
