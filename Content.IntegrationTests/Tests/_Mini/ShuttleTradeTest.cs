// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Server.VendingMachines;
using Content.Server.Shuttles.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Construction.Components;
using Content.Shared.Explosion.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.VendingMachines;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Trade post shuttle turret trade: flatpacks and ammunition are sold by the trade post
/// machines, and using an ammo item on its matching turret refills the turret resource.
/// </summary>
[TestFixture]
public sealed class ShuttleTradeTest
{
    private static readonly Dictionary<string, int> FlatpackPrices = new()
    {
        ["MiniShuttleMachineGunFlatpack"] = 10_000,
        ["MiniShuttleLaserFlatpack"] = 12_000,
        ["MiniShuttleHarpoonFlatpack"] = 12_000,
    };

    private static readonly Dictionary<string, string> FlatpackTargets = new()
    {
        ["MiniShuttleMachineGunFlatpack"] = "MiniShuttleMachineGun",
        ["MiniShuttleLaserFlatpack"] = "MiniShuttleLaser",
        ["MiniShuttleHarpoonFlatpack"] = "MiniShuttleHarpoon",
    };

    private static readonly (string Item, string Turret, int Price)[] AmmoItems =
    {
        ("MiniShuttleMachineGunAmmo", "MiniShuttleMachineGun", 1200),
        ("MiniShuttleLaserAmmo", "MiniShuttleLaser", 1500),
        ("MiniShuttleIonAmmo", "MiniShuttleIon", 2000),
        ("MiniShuttleGrenadeAmmo", "MiniShuttleGrenade", 2500),
        ("MiniShuttleAutocannonAmmo", "MiniShuttleAutocannon", 2000),
        ("MiniShuttleRailgunAmmo", "MiniShuttleRailgun", 5000),
        ("MiniShuttleRocketAmmo", "MiniShuttleRocket", 3000),
    };

    [Test]
    public async Task ShuttleFlatpacksAndAmmoAreSoldAndRefillTurrets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();
        var vending = server.System<VendingMachineSystem>();
        var gun = server.System<GunSystem>();
        var batteries = server.System<SharedBatterySystem>();
        var materialStorage = server.System<SharedMaterialStorageSystem>();
        var tierSystem = server.System<ShuttleTurretTierSystem>();
        var turretAmmo = server.System<ShuttleTurretAmmoSystem>();
        var hands = server.System<SharedHandsSystem>();

        // Trademall and lodge flatpack machines both sell the turret flatpacks and all ammo.
        foreach (var inventoryId in new[] { "FlatpackVendInventory", "ExpeditionaryFlatpackVendInventory" })
        {
            var inventory = protoMan.Index<VendingMachineInventoryPrototype>(inventoryId);
            Assert.Multiple(() =>
            {
                foreach (var (item, price) in FlatpackPrices)
                {
                    Assert.That(inventory.StartingInventory.ContainsKey(item), Is.True,
                        $"{inventoryId} must sell {item}");
                    Assert.That(vending.GetVendPrice(inventoryId, item), Is.EqualTo(price),
                        $"{item} price in {inventoryId}");
                }

                foreach (var (item, _, price) in AmmoItems)
                {
                    Assert.That(inventory.StartingInventory.ContainsKey(item), Is.True,
                        $"{inventoryId} must sell {item}");
                    Assert.That(vending.GetVendPrice(inventoryId, item), Is.EqualTo(price),
                        $"{item} price in {inventoryId}");
                }
            });
        }

        var weaponry = protoMan.Index<VendingMachineInventoryPrototype>("WeaponryWorksVendPOIInventory");
        Assert.Multiple(() =>
        {
            foreach (var (item, _, price) in AmmoItems)
            {
                Assert.That(weaponry.StartingInventory.ContainsKey(item), Is.True,
                    $"WeaponryWorks must sell {item}");
                Assert.That(vending.GetVendPrice("WeaponryWorksVendPOIInventory", item), Is.EqualTo(price),
                    $"{item} price in WeaponryWorks");
            }
        });

        // Flatpacks unpack their base turret prototypes, ammo items carry their turret match.
        Assert.Multiple(() =>
        {
            foreach (var (flatpackId, target) in FlatpackTargets)
            {
                var flatpack = protoMan.Index<EntityPrototype>(flatpackId);
                Assert.That(flatpack.TryGetComponent<FlatpackComponent>(out var comp, compFact), Is.True,
                    $"{flatpackId} must have a Flatpack component");
                Assert.That(comp!.Entity, Is.EqualTo(new EntProtoId(target)),
                    $"{flatpackId} must unpack into {target}");
            }

            foreach (var (item, turret, _) in AmmoItems)
            {
                var proto = protoMan.Index<EntityPrototype>(item);
                Assert.That(proto.TryGetComponent<ShuttleTurretAmmoComponent>(out var comp, compFact), Is.True,
                    $"{item} must have a ShuttleTurretAmmo component");
                Assert.That(comp!.Turret.Id, Is.EqualTo(turret),
                    $"{item} must match {turret}");
            }
        });

        // Sprites load lazily on the client, so verify every ammo state resolves.
        await client.WaitIdleAsync();
        await client.WaitPost(() =>
        {
            var cache = client.ResolveDependency<IResourceCache>();
            var rsi = cache.GetResource<RSIResource>(new ResPath("/Textures/_Mini/Structures/Shuttles/ammunition.rsi")).RSI;
            foreach (var state in new[] { "machinegun", "laser", "ion", "grenade", "autocannon", "railgun", "plasma", "rocket" })
                Assert.That(rsi.TryGetState(state, out _), Is.True, $"ammunition.rsi is missing state {state}");
        });

        var map = await pair.CreateTestMap();
        EntityUid actor = default;
        EntityUid machineGun = default;
        EntityUid laser = default;
        EntityUid plasma = default;
        EntityUid grenade = default;
        EntityUid unloadedAmmo = default;
        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x <= 4; x++)
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 1.5f, 0.5f));
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(grid, 2.5f, 0.5f));
            plasma = entMan.SpawnEntity("MiniShuttlePlasma", new EntityCoordinates(grid, 3.5f, 0.5f));
            grenade = entMan.SpawnEntity("MiniShuttleGrenade", new EntityCoordinates(grid, 4.5f, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            // BasicEntityAmmoProvider: the machine gun belt refills to capacity.
            var basic = entMan.GetComponent<BasicEntityAmmoProviderComponent>(machineGun);
            Assert.That(basic.Capacity, Is.EqualTo(60), "machine gun belt capacity");
            gun.UpdateBasicEntityAmmoCount((machineGun, basic), 10);
            Assert.That(basic.Count, Is.EqualTo(10), "machine gun belt depletion");

            var mgCoords = entMan.GetComponent<TransformComponent>(machineGun).Coordinates;
            var mgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", mgCoords);
            entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, mgAmmo, machineGun, mgCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(basic.Capacity), "machine gun belt must refill to capacity");
                Assert.That(entMan.IsQueuedForDeletion(mgAmmo), Is.True, "applied ammo must be consumed");
            });

            var fullMgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", mgCoords);
            entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, fullMgAmmo, machineGun, mgCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(basic.Capacity));
                Assert.That(entMan.IsQueuedForDeletion(fullMgAmmo), Is.False, "ammo must not be consumed when full");
            });

            // Battery: the laser machine gun battery refills and updates its shot counter.
            var laserBattery = entMan.GetComponent<BatteryComponent>(laser);
            var laserProvider = entMan.GetComponent<BatteryAmmoProviderComponent>(laser);
            batteries.SetCharge((laser, laserBattery), 500f);
            Assert.Multiple(() =>
            {
                Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(500f));
                Assert.That(laserProvider.Shots, Is.EqualTo(5), "laser battery must be depleted");
            });

            var laserCoords = entMan.GetComponent<TransformComponent>(laser).Coordinates;
            var wrongAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", laserCoords);
            entMan.EventBus.RaiseLocalEvent(laser, new InteractUsingEvent(actor, wrongAmmo, laser, laserCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(500f), "wrong ammo must not charge the battery");
                Assert.That(entMan.IsQueuedForDeletion(wrongAmmo), Is.False, "wrong ammo must not be consumed");
            });

            var laserAmmo = entMan.SpawnEntity("MiniShuttleLaserAmmo", laserCoords);
            entMan.EventBus.RaiseLocalEvent(laser, new InteractUsingEvent(actor, laserAmmo, laser, laserCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(laserBattery.MaxCharge), "laser battery must refill");
                Assert.That(laserProvider.Shots, Is.EqualTo(45), "laser shot counter must refill");
                Assert.That(entMan.IsQueuedForDeletion(laserAmmo), Is.True, "applied laser ammo must be consumed");
            });

            var plasmaStorage = entMan.GetComponent<MaterialStorageComponent>(plasma);
            Assert.Multiple(() =>
            {
                Assert.That(materialStorage.GetMaterialAmount(plasma, "Plasma", plasmaStorage), Is.EqualTo(3000),
                    "plasma starts with a full tank");
                Assert.That(gun.GetAmmoCount(plasma), Is.EqualTo(150), "plasma starts with 150 shots");
            });

            // Magazine: the grenade launcher spawns with a full standard frag cartridge (4 shells).
            var grenadeCoords = entMan.GetComponent<TransformComponent>(grenade).Coordinates;
            Assert.That(gun.GetMagazineEntity(grenade), Is.Not.Null, "grenade launcher must spawn with a cartridge");
            var fragMag = gun.GetMagazineEntity(grenade)!.Value;
            var fragAmmo = entMan.GetComponent<BallisticAmmoProviderComponent>(fragMag);
            Assert.Multiple(() =>
            {
                Assert.That(fragAmmo.Capacity, Is.EqualTo(4), "grenade cartridge capacity");
                Assert.That(fragAmmo.Count, Is.EqualTo(4), "grenade cartridge starts full");
                Assert.That(fragAmmo.Proto?.Id, Is.EqualTo("GrenadeFrag"));
            });

            // Trade ammo refills the loaded cartridge and is not wasted when full.
            gun.SetBallisticUnspawned((fragMag, fragAmmo), 1);
            var grenadeAmmo = entMan.SpawnEntity("MiniShuttleGrenadeAmmo", grenadeCoords);
            entMan.EventBus.RaiseLocalEvent(grenade, new InteractUsingEvent(actor, grenadeAmmo, grenade, grenadeCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(fragAmmo.Count, Is.EqualTo(fragAmmo.Capacity), "grenade ammo must refill the cartridge");
                Assert.That(entMan.IsQueuedForDeletion(grenadeAmmo), Is.True, "applied grenade ammo must be consumed");
            });

            var fullGrenadeAmmo = entMan.SpawnEntity("MiniShuttleGrenadeAmmo", grenadeCoords);
            entMan.EventBus.RaiseLocalEvent(grenade, new InteractUsingEvent(actor, fullGrenadeAmmo, grenade, grenadeCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(fragAmmo.Count, Is.EqualTo(fragAmmo.Capacity));
                Assert.That(entMan.IsQueuedForDeletion(fullGrenadeAmmo), Is.False,
                    "grenade ammo must not be consumed when the cartridge is full");
            });

            // Standard Duster-style cartridges load into the launcher's magazine slot.
            var blastMag = entMan.SpawnEntity("MagazineGrenadeBlast", grenadeCoords);
            entMan.EventBus.RaiseLocalEvent(grenade, new InteractUsingEvent(actor, blastMag, grenade, grenadeCoords), true);
            Assert.That(gun.GetMagazineEntity(grenade), Is.EqualTo(blastMag), "blast cartridge must replace the loaded cartridge");
            var blastAmmo = entMan.GetComponent<BallisticAmmoProviderComponent>(blastMag);
            Assert.Multiple(() =>
            {
                Assert.That(blastAmmo.Proto?.Id, Is.EqualTo("GrenadeBlast"));
                Assert.That(blastAmmo.Count, Is.EqualTo(4), "blast cartridge starts full");
            });

            // One consumable item per family works for every MK tier of that turret.
            foreach (var tier in new[] { 2, 3 })
            {
                tierSystem.SetTurretTier(machineGun, tier);
                tierSystem.SetTurretTier(laser, tier);
                tierSystem.SetTurretTier(plasma, tier);

                Assert.Multiple(() =>
                {
                    Assert.That(basic.Proto?.Id, Is.EqualTo($"BulletShuttleMachineGunMk{tier}"),
                        "tier upgrade must select its tier projectile");
                    Assert.That(laserProvider.Prototype.Id, Is.EqualTo($"BulletShuttleLaserMk{tier}"));
                    Assert.That(entMan.GetComponent<MaterialAmmoProviderComponent>(plasma).Proto.Id,
                        Is.EqualTo($"BulletShuttlePlasmaMk{tier}"));
                });

                gun.UpdateBasicEntityAmmoCount((machineGun, basic), 10);
                var tierMgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", mgCoords);
                entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, tierMgAmmo, machineGun, mgCoords), true);
                Assert.Multiple(() =>
                {
                    Assert.That(basic.Count, Is.EqualTo(basic.Capacity), $"tier {tier} must accept the family ammo item");
                    Assert.That(entMan.IsQueuedForDeletion(tierMgAmmo), Is.True);
                });

                batteries.SetCharge((laser, laserBattery), 500f);
                var tierLaserAmmo = entMan.SpawnEntity("MiniShuttleLaserAmmo", laserCoords);
                entMan.EventBus.RaiseLocalEvent(laser, new InteractUsingEvent(actor, tierLaserAmmo, laser, laserCoords), true);
                Assert.Multiple(() =>
                {
                    Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(laserBattery.MaxCharge));
                    Assert.That(laserProvider.Shots, Is.EqualTo(45));
                    Assert.That(entMan.IsQueuedForDeletion(tierLaserAmmo), Is.True);
                });

                // Upgrading must keep the loaded tank untouched; sheets still refuel it.
                Assert.That(materialStorage.GetMaterialAmount(plasma, "Plasma", plasmaStorage), Is.EqualTo(3000));
            }

            // Ammo-fed turrets give their supply to the user like a removed magazine;
            // electric turrets do not have a removable ammo item.
            Assert.That(turretAmmo.TryUnloadAmmo(laser, actor), Is.False,
                "electric turrets must not yield an ammo item");
            gun.UpdateBasicEntityAmmoCount((machineGun, basic), 10);
            Assert.That(turretAmmo.TryUnloadAmmo(machineGun, actor), Is.True,
                "machine gun must allow its ammo supply to be removed");
            EntityUid? unloaded = null;
            foreach (var held in hands.EnumerateHeld(actor))
            {
                if (entMan.GetComponent<MetaDataComponent>(held).EntityPrototype?.ID == "MiniShuttleMachineGunAmmo")
                {
                    unloaded = held;
                    break;
                }
            }
            Assert.That(unloaded, Is.Not.Null, "unloaded ammo must be placed in the user's hand");
            unloadedAmmo = unloaded!.Value;
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(0), "unloaded machine gun must be empty");
                Assert.That(entMan.GetComponent<MetaDataComponent>(unloadedAmmo).EntityPrototype?.ID,
                    Is.EqualTo("MiniShuttleMachineGunAmmo"), "unloaded item must be matching ammo");
                Assert.That(entMan.GetComponent<RechargeBasicEntityAmmoComponent>(machineGun).NextCharge, Is.Null,
                    "unloaded turret must not self-recharge");
            });
        });

        // Wait longer than the machine gun recharge cooldown; the unloaded belt must stay empty.
        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            var basic = entMan.GetComponent<BasicEntityAmmoProviderComponent>(machineGun);
            Assert.That(basic.Count, Is.EqualTo(0), "unloaded turret must stay empty until it is loaded");
            var coords = entMan.GetComponent<TransformComponent>(machineGun).Coordinates;
            entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, unloadedAmmo, machineGun, coords), true);
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(10), "unloaded ammo item must restore its remaining rounds");
                Assert.That(entMan.IsQueuedForDeletion(unloadedAmmo), Is.True, "reloaded ammo item must be consumed");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GrenadeCartridgesFireOrdinaryGrenadesAndTierScalesThem()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var gun = server.System<GunSystem>();
        var tierSystem = server.System<ShuttleTurretTierSystem>();
        var map = await pair.CreateTestMap();
        EntityUid turret = default;
        await server.WaitPost(() =>
        {
            turret = entMan.SpawnEntity("MiniShuttleGrenade", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var target = new EntityCoordinates(map.Grid.Owner, -2.5f, 0.5f);

            float Fire(int tier)
            {
                if (tier > 1)
                    tierSystem.SetTurretTier(turret, tier);
                var gunComp = entMan.GetComponent<GunComponent>(turret);
                gunComp.NextFire = TimeSpan.Zero;
                Assert.That(gun.AttemptShoot(turret, (turret, gunComp), target), Is.True,
                    $"tier {tier} grenade launcher must fire");

                var explosion = 0f;
                var fired = new List<EntityUid>();
                var query = entMan.EntityQueryEnumerator<ExplosiveComponent>();
                while (query.MoveNext(out var uid, out var comp))
                {
                    if (entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID != "BulletGrenadeFrag")
                        continue;
                    explosion = comp.TotalIntensity;
                    fired.Add(uid);
                }

                Assert.That(fired, Is.Not.Empty, "fired shell must be an ordinary BulletGrenadeFrag");
                foreach (var uid in fired)
                    entMan.DeleteEntity(uid);
                return explosion;
            }

            Assert.That(Fire(1), Is.EqualTo(75f).Within(0.001f), "base frag grenade explosion");
            Assert.That(Fire(2), Is.EqualTo(93.75f).Within(0.001f), "Mk II must scale the ordinary frag grenade");
            Assert.That(Fire(3), Is.EqualTo(112.5f).Within(0.001f), "Mk III must scale the ordinary frag grenade");
        });

        await pair.CleanReturnAsync();
    }
}
