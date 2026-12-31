// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Server.VendingMachines;
using Content.Server.Shuttles.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Containers.ItemSlots;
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
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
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

    private static string Plain(string markup) => FormattedMessage.FromMarkupOrThrow(markup).ToString();

    private static readonly (string Item, string Turret, int Price, int AmmoCount)[] AmmoItems =
    {
        ("MiniShuttleMachineGunAmmo", "MiniShuttleMachineGun", 1200, 500),
        ("MiniShuttleLaserAmmo", "MiniShuttleLaser", 1500, 45),
        ("MiniShuttleIonAmmo", "MiniShuttleIon", 2000, 4),
        ("MiniShuttleAutocannonAmmo", "MiniShuttleAutocannon", 2000, 100),
        ("MiniShuttleRailgunAmmo", "MiniShuttleRailgun", 5000, 25),
        ("MiniShuttleRocketAmmo", "MiniShuttleRocket", 3000, 10),
    };

    private static readonly Dictionary<string, int> GrenadeCartridges = new()
    {
        ["MagazineGrenadeFrag"] = 2500,
        ["MagazineGrenadeBlast"] = 3000,
        ["MagazineGrenadeEMP"] = 3000,
        ["MagazineGrenadeFlash"] = 2000,
        ["MagazineGrenadeBaton"] = 2000,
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

                foreach (var (item, _, price, _) in AmmoItems)
                {
                    Assert.That(inventory.StartingInventory.ContainsKey(item), Is.True,
                        $"{inventoryId} must sell {item}");
                    Assert.That(vending.GetVendPrice(inventoryId, item), Is.EqualTo(price),
                        $"{item} price in {inventoryId}");
                }

                foreach (var (item, price) in GrenadeCartridges)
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
            foreach (var (item, _, price, _) in AmmoItems)
            {
                Assert.That(weaponry.StartingInventory.ContainsKey(item), Is.True,
                    $"WeaponryWorks must sell {item}");
                Assert.That(vending.GetVendPrice("WeaponryWorksVendPOIInventory", item), Is.EqualTo(price),
                    $"{item} price in WeaponryWorks");
            }

            foreach (var (item, price) in GrenadeCartridges)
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

            foreach (var (item, turret, _, ammoCount) in AmmoItems)
            {
                var proto = protoMan.Index<EntityPrototype>(item);
                Assert.That(proto.TryGetComponent<ShuttleTurretAmmoComponent>(out var comp, compFact), Is.True,
                    $"{item} must have a ShuttleTurretAmmo component");
                Assert.That(comp!.Turret.Id, Is.EqualTo(turret),
                    $"{item} must match {turret}");
                Assert.That(comp.AmmoCount, Is.EqualTo(ammoCount),
                    $"{item} must carry a fixed ammo count");
            }

            Assert.That(protoMan.HasIndex<EntityPrototype>("MiniShuttleGrenadeAmmo"), Is.False,
                "specialized shuttle grenade ammo must be removed; ordinary cartridges are used instead");

            foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.TryGetComponent<ShuttleTurretAmmoComponent>(out var ammoComp, compFact))
                    Assert.That(ammoComp.AmmoCount, Is.GreaterThan(0), $"{proto.ID} must define ammoCount");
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
        EntityUid examiner = default;
        EntityUid machineGun = default;
        EntityUid laser = default;
        EntityUid ion = default;
        EntityUid plasma = default;
        EntityUid grenade = default;
        EntityUid mgAmmo = default;
        EntityUid laserAmmo = default;
        EntityUid ionAmmo = default;
        EntityUid unloadedAmmo = default;
        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            var maps = server.System<SharedMapSystem>();
            for (var x = 0; x <= 5; x++)
            {
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);
                maps.SetTile(grid, gridComp, new Vector2i(x, 1), map.Tile.Tile);
            }

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            examiner = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 3.5f, 1.5f));
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 1.5f, 0.5f));
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(grid, 2.5f, 0.5f));
            plasma = entMan.SpawnEntity("MiniShuttlePlasma", new EntityCoordinates(grid, 3.5f, 0.5f));
            grenade = entMan.SpawnEntity("MiniShuttleGrenade", new EntityCoordinates(grid, 4.5f, 0.5f));
            ion = entMan.SpawnEntity("MiniShuttleIon", new EntityCoordinates(grid, 5.5f, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            // BasicEntityAmmoProvider: the machine gun belt refills to capacity.
            var basic = entMan.GetComponent<BasicEntityAmmoProviderComponent>(machineGun);
            Assert.That(basic.Capacity, Is.EqualTo(500), "machine gun belt capacity");
            gun.UpdateBasicEntityAmmoCount((machineGun, basic), 10);
            Assert.That(basic.Count, Is.EqualTo(10), "machine gun belt depletion");

            var mgCoords = entMan.GetComponent<TransformComponent>(machineGun).Coordinates;
            mgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", mgCoords);
            entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, mgAmmo, machineGun, mgCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(basic.Capacity), "machine gun belt must refill to capacity");
                Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(mgAmmo).AmmoCount, Is.EqualTo(10),
                    "machine gun ammo box must keep rounds that did not fit");
                Assert.That(entMan.IsQueuedForDeletion(mgAmmo), Is.False, "partially used ammo must not be consumed");
            });

            var fullMgAmmo = entMan.SpawnEntity("MiniShuttleMachineGunAmmo", mgCoords);
            entMan.EventBus.RaiseLocalEvent(machineGun, new InteractUsingEvent(actor, fullMgAmmo, machineGun, mgCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(basic.Count, Is.EqualTo(basic.Capacity));
                Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(fullMgAmmo).AmmoCount, Is.EqualTo(500),
                    "unused ammo box must keep its full count");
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

            laserAmmo = entMan.SpawnEntity("MiniShuttleLaserAmmo", laserCoords);
            entMan.EventBus.RaiseLocalEvent(laser, new InteractUsingEvent(actor, laserAmmo, laser, laserCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(laserBattery.MaxCharge), "laser battery must refill");
                Assert.That(laserProvider.Shots, Is.EqualTo(45), "laser shot counter must refill");
                Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(laserAmmo).AmmoCount, Is.EqualTo(5),
                    "laser battery pack must keep shots that did not fit");
                Assert.That(entMan.IsQueuedForDeletion(laserAmmo), Is.False, "partially used laser ammo must not be consumed");
            });

            // Ion cannon packs are also counted in shots, not fully dumped into the battery.
            var ionBattery = entMan.GetComponent<BatteryComponent>(ion);
            var ionProvider = entMan.GetComponent<BatteryAmmoProviderComponent>(ion);
            batteries.SetCharge((ion, ionBattery), 1000f);
            Assert.Multiple(() =>
            {
                Assert.That(ionProvider.Shots, Is.EqualTo(1), "ion cannon must be depleted to one shot");
                Assert.That(ionProvider.Capacity, Is.EqualTo(4), "ion cannon holds four shots");
            });

            var ionCoords = entMan.GetComponent<TransformComponent>(ion).Coordinates;
            ionAmmo = entMan.SpawnEntity("MiniShuttleIonAmmo", ionCoords);
            entMan.EventBus.RaiseLocalEvent(ion, new InteractUsingEvent(actor, ionAmmo, ion, ionCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(batteries.GetCharge((ion, ionBattery)), Is.EqualTo(ionBattery.MaxCharge), "ion battery must refill");
                Assert.That(ionProvider.Shots, Is.EqualTo(4), "ion shot counter must refill");
                Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(ionAmmo).AmmoCount, Is.EqualTo(1),
                    "ion battery pack must keep the shot that did not fit");
                Assert.That(entMan.IsQueuedForDeletion(ionAmmo), Is.False, "partially used ion ammo must not be consumed");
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

            // Standard Duster-style cartridges load into the launcher's magazine slot.
            foreach (var cartridge in new[]
                     {
                         "MagazineGrenadeBlast", "MagazineGrenadeEMP", "MagazineGrenadeFlash", "MagazineGrenadeBaton",
                         "MagazineGrenadeFrag",
                     })
            {
                var loadedMag = entMan.SpawnEntity(cartridge, grenadeCoords);
                entMan.EventBus.RaiseLocalEvent(grenade, new InteractUsingEvent(actor, loadedMag, grenade, grenadeCoords), true);
                Assert.That(gun.GetMagazineEntity(grenade), Is.EqualTo(loadedMag),
                    $"{cartridge} must replace the loaded cartridge");
                var loadedAmmo = entMan.GetComponent<BallisticAmmoProviderComponent>(loadedMag);
                Assert.Multiple(() =>
                {
                    Assert.That(loadedAmmo.Proto, Is.Not.Null, $"{cartridge} must have a projectile prototype");
                    Assert.That(loadedAmmo.Count, Is.EqualTo(loadedAmmo.Capacity), $"{cartridge} must start full");
                });

                // Free the actor's hands so the next swap always has room for the ejected cartridge.
                foreach (var held in new List<EntityUid>(hands.EnumerateHeld(actor)))
                    hands.TryDrop(actor, held, checkActionBlocker: false);
            }

            // An empty cartridge cannot refill itself and must be replaced on turret startup.
            var slots = server.System<ItemSlotsSystem>();
            Assert.That(slots.TryEject(grenade, SharedGunSystem.MagazineSlot, null, out _, doAfter: false), Is.True,
                "loaded cartridge must eject from the launcher");
            var emptyMag = entMan.SpawnEntity("MagazineGrenadeEmpty", grenadeCoords);
            Assert.That(slots.TryInsert(grenade, SharedGunSystem.MagazineSlot, emptyMag, null), Is.True,
                "empty cartridge must fit into the launcher");
            Assert.That(gun.GetMagazineEntity(grenade), Is.EqualTo(emptyMag), "empty cartridge must be loaded");
            Assert.That(entMan.GetComponent<BallisticAmmoProviderComponent>(emptyMag).Proto, Is.Null,
                "empty cartridge must have no projectile prototype");

            entMan.RemoveComponent<ShuttleTurretComponent>(grenade);
            entMan.AddComponent<ShuttleTurretComponent>(grenade);
            var replaced = gun.GetMagazineEntity(grenade);
            Assert.That(replaced, Is.Not.Null, "startup must install a cartridge");
            Assert.That(replaced, Is.Not.EqualTo(emptyMag), "startup must replace the empty cartridge");
            var replacedAmmo = entMan.GetComponent<BallisticAmmoProviderComponent>(replaced!.Value);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<MetaDataComponent>(replaced.Value).EntityPrototype?.ID,
                    Is.EqualTo("MagazineGrenadeFrag"), "replacement cartridge must be frag");
                Assert.That(replacedAmmo.Count, Is.EqualTo(4), "replacement cartridge must be full");
                Assert.That(entMan.IsQueuedForDeletion(emptyMag), Is.True, "empty cartridge must be deleted");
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
                    Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(tierMgAmmo).AmmoCount, Is.EqualTo(10),
                        $"tier {tier} must keep unused machine gun rounds");
                    Assert.That(entMan.IsQueuedForDeletion(tierMgAmmo), Is.False,
                        $"tier {tier} partially used machine gun ammo must not be consumed");
                });

                batteries.SetCharge((laser, laserBattery), 500f);
                var tierLaserAmmo = entMan.SpawnEntity("MiniShuttleLaserAmmo", laserCoords);
                entMan.EventBus.RaiseLocalEvent(laser, new InteractUsingEvent(actor, tierLaserAmmo, laser, laserCoords), true);
                Assert.Multiple(() =>
                {
                    Assert.That(batteries.GetCharge((laser, laserBattery)), Is.EqualTo(laserBattery.MaxCharge));
                    Assert.That(laserProvider.Shots, Is.EqualTo(45));
                    Assert.That(entMan.GetComponent<ShuttleTurretAmmoComponent>(tierLaserAmmo).AmmoCount, Is.EqualTo(5),
                        $"tier {tier} must keep unused laser shots");
                    Assert.That(entMan.IsQueuedForDeletion(tierLaserAmmo), Is.False,
                        $"tier {tier} partially used laser ammo must not be consumed");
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

            // Examine shows live counts on turrets and on ammo boxes, not just on the combat console.
            var examine = server.System<Content.Server.Examine.ExamineSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(examine.GetExamineText(machineGun, examiner).ToString(),
                    Does.Contain(Loc.GetString("recharge-basic-entity-ammo-count", ("count", 10), ("capacity", 500))),
                    "machine gun examine must show belt rounds");
                Assert.That(examine.GetExamineText(machineGun, examiner).ToString(),
                    Does.Contain(Loc.GetString("shuttle-turret-examine-tier", ("tier", "Mk III"))),
                    "upgraded turret examine must show its tier");
                Assert.That(examine.GetExamineText(laser, examiner).ToString(),
                    Does.Contain(Plain(Loc.GetString("gun-battery-charge-examine",
                        ("color", "yellow"), ("count", 45), ("charge", "4500"), ("maxCharge", "4500")))),
                    "laser examine must show charge and shots");
                Assert.That(examine.GetExamineText(ion, examiner).ToString(),
                    Does.Contain(Plain(Loc.GetString("gun-battery-charge-examine",
                        ("color", "yellow"), ("count", 4), ("charge", "4000"), ("maxCharge", "4000")))),
                    "ion examine must show charge and shots");

                var plasmaName = Loc.GetString(protoMan.Index<MaterialPrototype>("Plasma").Name);
                Assert.That(examine.GetExamineText(plasma, examiner).ToString(),
                    Does.Contain(Loc.GetString("material-ammo-provider-examine",
                        ("material", plasmaName), ("amount", 3000), ("limit", 3000), ("count", 150), ("capacity", 150))),
                    "plasma examine must show plasma units and shots");
                Assert.That(examine.GetExamineText(grenade, examiner).ToString(),
                    Does.Contain(Plain(Loc.GetString("gun-magazine-turret-examine",
                        ("color", "yellow"), ("count", 4), ("capacity", 4)))),
                    "grenade launcher examine must show loaded grenades");

                Assert.That(examine.GetExamineText(mgAmmo, examiner).ToString(),
                    Does.Contain(Loc.GetString("shuttle-turret-ammo-examine-rounds", ("count", 10))),
                    "machine gun ammo box examine must show remaining rounds");
                Assert.That(examine.GetExamineText(laserAmmo, examiner).ToString(),
                    Does.Contain(Plain(Loc.GetString("shuttle-turret-ammo-examine-battery",
                        ("color", "yellow"), ("count", 5), ("charge", "500")))),
                    "laser ammo examine must show remaining shots");
                Assert.That(examine.GetExamineText(ionAmmo, examiner).ToString(),
                    Does.Contain(Plain(Loc.GetString("shuttle-turret-ammo-examine-battery",
                        ("color", "yellow"), ("count", 1), ("charge", "1000")))),
                    "ion ammo examine must show remaining shot");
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
