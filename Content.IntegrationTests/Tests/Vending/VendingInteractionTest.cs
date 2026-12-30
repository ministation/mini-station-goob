// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Mini.Payroll;
using Content.Server.Cargo.Components;
using Content.Server.Spawners.Components;
using Content.Server.VendingMachines;
using Content.Shared._Mini.Typan;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Damage.Systems;
using Content.Shared.Station.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Vending;

public sealed class VendingInteractionTest : InteractionTest
{
    private const string VendingMachineProtoId = "InteractionTestVendingMachine";

    private const string FreeVendingMachineProtoId = "InteractionTestFreeVendingMachine";

    private const string VendedItemProtoId = "InteractionTestItem";

    private const string RestockBoxProtoId = "InteractionTestRestockBox";

    private const string RestockBoxOtherProtoId = "InteractionTestRestockBoxOther";
    private const string WeaponVendingMachineProtoId = "InteractionTestWeaponVendingMachine";
    private const int ChocolateSnackPrice = 80;
    private static readonly ProtoId<DamageTypePrototype> TestDamageType = "Blunt";

    [TestPrototypes]
    private const string TestPrototypes = $@"
- type: entity
  parent: BaseItem
  id: {VendedItemProtoId}
  name: {VendedItemProtoId}

- type: vendingMachineInventory
  id: InteractionTestVendingInventory
  startingInventory:
    {VendedItemProtoId}: 5

- type: vendingMachineInventory
  id: InteractionTestVendingInventoryOther
  startingInventory:
    {VendedItemProtoId}: 5

- type: vendingMachineInventory
  id: InteractionTestWeaponInventory
  startingInventory:
    WeaponPistolMk58: 1
    WeaponRifleLecter: 1
    MagazineBoxPistol: 1

- type: entity
  parent: BaseVendingMachineRestock
  id: {RestockBoxProtoId}
  components:
  - type: VendingMachineRestock
    canRestock:
    - InteractionTestVendingInventory

- type: entity
  parent: BaseVendingMachineRestock
  id: {RestockBoxOtherProtoId}
  components:
  - type: VendingMachineRestock
    canRestock:
    - InteractionTestVendingInventoryOther

- type: entity
  id: {VendingMachineProtoId}
  parent: VendingMachine
  components:
  - type: VendingMachine
    pack: InteractionTestVendingInventory
    ejectDelay: 0 # no delay to speed up tests
  - type: Sprite
    sprite: error.rsi

- type: entity
  id: {FreeVendingMachineProtoId}
  parent: VendingMachine
  components:
  - type: VendingMachine
    pack: AmmoVendInventory # exempt pack: special-role gear stays free
    ejectDelay: 0
  - type: Sprite
    sprite: error.rsi

- type: entity
  id: {WeaponVendingMachineProtoId}
  parent: VendingMachine
  components:
  - type: VendingMachine
    pack: InteractionTestWeaponInventory
    ejectDelay: 0
  - type: Sprite
    sprite: error.rsi
";

    [Test]
    public async Task InteractUITest()
    {
        await SpawnTarget(VendingMachineProtoId);

        // Should start with no BUI open
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI was open unexpectedly.");

        // Unpowered vending machine does not open BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI opened without power.");

        // Power the vending machine
        var apc = await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);

        // Interacting with powered vending machine opens BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "BUI failed to open.");

        // Interacting with it again closes the BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI failed to close on interaction.");

        // Reopen BUI for the next check
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "BUI failed to reopen.");

        // Remove power
        await Delete(apc);
        await RunTicks(1);

        // The BUI should close when power is lost
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI failed to close on power loss.");
    }

    [Test]
    public async Task DispenseItemTest()
    {
        await SpawnTarget(FreeVendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);

        var vendingSystem = SEntMan.System<VendingMachineSystem>();
        var items = vendingSystem.GetAllInventory(vendorEnt);

        // Verify initial item count
        Assert.That(items, Is.Not.Empty, $"{FreeVendingMachineProtoId} spawned with no items.");

        var item = items.First(o => o.Amount > 0);
        var initialAmount = item.Amount;

        // Power the vending machine
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);

        // Open the BUI
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "BUI failed to open.");

        // Request an item be dispensed
        var ev = new VendingMachineEjectMessage(InventoryType.Regular, item.ID);
        await SendBui(VendingMachineUiKey.Key, ev);

        // Make sure the stock decreased
        var after = vendingSystem.GetAllInventory(vendorEnt).First(o => o.ID == item.ID);
        Assert.That(after.Amount, Is.EqualTo(initialAmount - 1), "Stocked item count did not decrease.");
        Assert.That(CountEntities(item.ID), Is.EqualTo(1), "Dispensed item was not spawned.");
    }

    [Test]
    public async Task TypanStationMachinesAreFreeTest()
    {
        Assert.That(ProtoMan.Index<EntityPrototype>("StandardTypanStation").Components.ContainsKey("TypanStation"),
            Is.True, "StandardTypanStation should carry the TypanStation marker.");

        await SpawnTarget(VendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();
        var vendingComp = SEntMan.GetComponent<VendingMachineComponent>(vendorEnt);

        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.IsTypanMachine(vendorEnt), Is.False, "Machine without a station should not be Typan.");
            Assert.That(vendingSystem.GetVendPrice("GetmoreChocolateCorpInventory", "FoodSnackChocolate", vendorEnt),
                Is.EqualTo(ChocolateSnackPrice), "Machine without a station should keep the regular price.");
        });

        EntityUid typanStation = default;
        EntityUid regularStation = default;
        await Server.WaitPost(() =>
        {
            typanStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationDataComponent>(typanStation);
            SEntMan.EnsureComponent<TypanStationComponent>(typanStation);

            regularStation = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.EnsureComponent<StationDataComponent>(regularStation);

            SEntMan.EnsureComponent<StationMemberComponent>(MapData.Grid.Owner).Station = typanStation;
        });

        var typanState = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, vendingComp, null, GameTick.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.IsTypanMachine(vendorEnt), Is.True, "Machine on a Typan station should be detected.");
            Assert.That(vendingSystem.GetVendPrice("GetmoreChocolateCorpInventory", "FoodSnackChocolate", vendorEnt),
                Is.EqualTo(0), "Typan station snack machines should be free.");
            Assert.That(vendingSystem.GetVendPrice("RobustSoftdrinksInventory", "DrinkColaCan", vendorEnt),
                Is.EqualTo(0), "Typan station drink machines should be free.");
            Assert.That(vendingSystem.GetVendPrice("InteractionTestVendingInventory", VendedItemProtoId, vendorEnt),
                Is.EqualTo(0), "Typan station unlisted packs should be free.");
            Assert.That(vendingSystem.GetVendPrice("AmmoVendInventory", "MagazineBoxCaselessRifle", vendorEnt),
                Is.EqualTo(0), "Typan station exempt packs should stay free.");
            Assert.That(typanState?.Inventory[VendedItemProtoId].Price, Is.EqualTo(0),
                "Client state should expose free prices on a Typan station.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<StationMemberComponent>(MapData.Grid.Owner).Station = regularStation;
        });

        var regularState = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, vendingComp, null, GameTick.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.IsTypanMachine(vendorEnt), Is.False, "Station without the marker should not be Typan.");
            Assert.That(vendingSystem.GetVendPrice("GetmoreChocolateCorpInventory", "FoodSnackChocolate", vendorEnt),
                Is.EqualTo(ChocolateSnackPrice), "Other stations should keep regular prices.");
            Assert.That(vendingSystem.GetVendPrice("InteractionTestVendingInventory", VendedItemProtoId, vendorEnt),
                Is.EqualTo(VendingMachineSystem.DefaultVendPrice), "Other stations should keep the default price.");
            Assert.That(vendingSystem.GetVendPrice("AmmoVendInventory", "MagazineBoxCaselessRifle", vendorEnt),
                Is.EqualTo(0), "Exempt packs should stay free everywhere.");
            Assert.That(regularState?.Inventory[VendedItemProtoId].Price,
                Is.EqualTo(VendingMachineSystem.DefaultVendPrice), "Client state should expose regular prices off Typan.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<StationMemberComponent>(MapData.Grid.Owner);
            SEntMan.DeleteEntity(typanStation);
            SEntMan.DeleteEntity(regularStation);
        });
    }

    [Test]
    public async Task TradePostMachinesChargeForExemptPacksTest()
    {
        await SpawnTarget(VendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();
        var vendingComp = SEntMan.GetComponent<VendingMachineComponent>(vendorEnt);

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<AdventurerOutpostComponent>(MapData.Grid.Owner);
        });

        var state = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, vendingComp, null, GameTick.Zero);
        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.GetVendPrice("SecTechInventory", "SecurityWhistle", vendorEnt),
                Is.GreaterThan(0),
                "Exempt packs must be paid on the trade post.");
            Assert.That(vendingSystem.GetVendPrice("InteractionTestVendingInventory", VendedItemProtoId, vendorEnt),
                Is.EqualTo(VendingMachineSystem.DefaultVendPrice),
                "Unlisted packs must keep the default price on the trade post.");
            Assert.That(state?.Inventory[VendedItemProtoId].Price,
                Is.EqualTo(VendingMachineSystem.DefaultVendPrice),
                "Client state must expose the trade post price.");
            Assert.That(vendingSystem.GetVendPrice("AstroVendPOIInventory", "HandHeldMassScanner", vendorEnt),
                Is.EqualTo(250), "Handheld mass scanner must cost 250 credits.");
            Assert.That(vendingSystem.GetVendPrice("AstroVendInventory", "HandHeldMassScanner", vendorEnt),
                Is.EqualTo(250), "Station AstroVend must sell the mass scanner for 250 credits too.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<AdventurerOutpostComponent>(MapData.Grid.Owner);
            SEntMan.EnsureComponent<TradeStationComponent>(MapData.Grid.Owner);
        });

        Assert.That(vendingSystem.GetVendPrice("SecTechInventory", "SecurityWhistle", vendorEnt),
            Is.GreaterThan(0),
            "Old trade post grids must charge for exempt packs too.");

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<TradeStationComponent>(MapData.Grid.Owner);
            SEntMan.EnsureComponent<LateJoinOutpostComponent>(MapData.Grid.Owner);
        });

        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.GetVendPrice("SecTechInventory", "SecurityWhistle", vendorEnt),
                Is.GreaterThan(0),
                "Late-join outposts (trademall, lodge, NFSD) must charge for exempt packs.");
            Assert.That(vendingSystem.GetVendPrice("SalvageEquipmentInventory", "Crowbar", vendorEnt),
                Is.GreaterThan(0),
                "The salvage vendor must charge on a late-join outpost.");
            Assert.That(vendingSystem.GetVendPrice("SalvageEquipmentInventory", "ClothingOuterHardsuitSpatio", vendorEnt),
                Is.GreaterThan(vendingSystem.GetVendPrice("SalvageEquipmentInventory", "Crowbar", vendorEnt)),
                "The salvage hardsuit must cost more than a crowbar.");
            Assert.That(vendingSystem.GetVendPrice("LessLethalVendPOIInventory", "Stunbaton", vendorEnt),
                Is.InRange(500, 5000),
                "Less-lethal gear must be paid but still affordable on outposts.");
            Assert.That(vendingSystem.GetVendPrice("LessLethalVendPOIInventory", "Stunbaton", vendorEnt),
                Is.LessThan(vendingSystem.GetVendPrice("BountyVendPOIInventory", "Stunbaton", vendorEnt)),
                "Less-lethal gear must be cheaper in the LessLethalVend than in other outpost machines.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<LateJoinOutpostComponent>(MapData.Grid.Owner);
        });

        Assert.That(vendingSystem.GetVendPrice("SecTechInventory", "SecurityWhistle", vendorEnt), Is.EqualTo(0),
            "Exempt packs must stay free off the trade post.");
    }

    [Test]
    public async Task OutpostWeaponLoadoutsMatchHourlyPayTest()
    {
        await SpawnTarget(WeaponVendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();
        var vendingComp = SEntMan.GetComponent<VendingMachineComponent>(vendorEnt);

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<LateJoinOutpostComponent>(MapData.Grid.Owner);
        });

        const int wage = PayrollJobGrades.DefaultHourlyRate;
        var pistolMagazine = vendingSystem.GetVendPrice("PickNPackPOIInventory", "MagazinePistol", vendorEnt);
        var vest = vendingSystem.GetVendPrice("NfsdDrobeInventory", "ClothingOuterArmorBasic", vendorEnt);
        var spatio = vendingSystem.GetVendPrice("SalvageEquipmentInventory", "ClothingOuterHardsuitSpatio", vendorEnt);
        var security = vendingSystem.GetVendPrice("NfsdDrobeInventory", "ClothingOuterHardsuitSecurity", vendorEnt);
        var pistol = vendingSystem.GetVendPrice("WeaponryWorksVendPOIInventory", "WeaponPistolMk58", vendorEnt);
        var revolver = vendingSystem.GetVendPrice("PickNPackPOIInventory", "WeaponRevolverInspector", vendorEnt);
        var rifle = vendingSystem.GetVendPrice("WeaponryWorksVendPOIInventory", "WeaponRifleLecter", vendorEnt);
        var sniper = vendingSystem.GetVendPrice("PickNPackPOIInventory", "WeaponRifleDragunov", vendorEnt);
        var shotgun = vendingSystem.GetVendPrice("PickNPackPOIInventory", "WeaponShotgunEnforcer", vendorEnt);
        var laser = vendingSystem.GetVendPrice("PickNPackPOIInventory", "WeaponLaserCarbine", vendorEnt);
        var ammoBox = vendingSystem.GetVendPrice("WeaponryWorksVendPOIInventory", "MagazineBoxPistol", vendorEnt);
        var magazine = vendingSystem.GetVendPrice("PickNPackPOIInventory", "MagazineRifle", vendorEnt);

        var state = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, vendingComp, null, GameTick.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(pistol, Is.InRange(wage / 2, wage));
            Assert.That(pistolMagazine, Is.Positive);
            Assert.That(vest, Is.Positive);
            Assert.That(pistol + pistolMagazine + vest, Is.LessThanOrEqualTo(wage));
            Assert.That(revolver, Is.InRange(pistol + 1, 2 * wage));
            Assert.That(rifle + magazine, Is.InRange(wage + 1, 2 * wage));
            Assert.That(laser, Is.InRange(rifle, 2 * wage));
            Assert.That(shotgun, Is.InRange(rifle, 3 * wage));
            Assert.That(sniper, Is.InRange(shotgun + 1, 3 * wage));
            Assert.That(spatio, Is.InRange(1, wage / 2));
            Assert.That(security, Is.InRange(spatio + 1, wage));
            Assert.That(ammoBox, Is.GreaterThanOrEqualTo(500), "Ammunition boxes must be expensive.");
            Assert.That(magazine, Is.GreaterThanOrEqualTo(500), "Magazines must be expensive.");
            Assert.That(rifle, Is.GreaterThan(pistol), "Long guns must cost more than pistols.");
            Assert.That(state, Is.Not.Null, "Client state must be available.");
            Assert.That(state!.Inventory["WeaponPistolMk58"].Price, Is.EqualTo(pistol),
                "Client state must expose the per-item pistol price.");
            Assert.That(state!.Inventory["WeaponRifleLecter"].Price, Is.EqualTo(rifle),
                "Client state must expose the per-item rifle price.");
            Assert.That(state!.Inventory["MagazineBoxPistol"].Price, Is.EqualTo(ammoBox),
                "Client state must expose the per-item ammunition price.");
            Assert.That(state!.Inventory.Values.Select(e => e.Price).Distinct().Count(), Is.GreaterThan(1),
                "One machine must have different prices for different items.");
        });

        await Server.WaitPost(() =>
        {
            SEntMan.RemoveComponent<LateJoinOutpostComponent>(MapData.Grid.Owner);
        });
    }

    [Test]
    public async Task PaidMachineDoesNotDispenseWithoutAccountTest()
    {
        await SpawnTarget(VendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();

        var hasActor = false;
        await Server.WaitPost(() =>
        {
            hasActor = SEntMan.HasComponent<ActorComponent>(SPlayer);
            var component = SEntMan.GetComponent<VendingMachineComponent>(vendorEnt);
            vendingSystem.AuthorizedVend(vendorEnt, SPlayer, InventoryType.Regular, VendedItemProtoId, component);
        });
        Assert.That(hasActor, "Test player must have an actor component.");
        await RunTicks(15);

        var items = vendingSystem.GetAllInventory(vendorEnt);
        Assert.That(items.First().Amount, Is.EqualTo(5), "Paid machine dispensed without a payroll account.");
        Assert.That(CountEntities(VendedItemProtoId), Is.EqualTo(0), "Paid machine spawned an item without payment.");
    }

    [Test]
    public async Task RestockTest()
    {
        var vendingSystem = SEntMan.System<VendingMachineSystem>();

        await SpawnTarget(VendingMachineProtoId);
        var vendorEnt = SEntMan.GetEntity(Target.Value);

        var items = vendingSystem.GetAllInventory(vendorEnt);

        Assert.That(items, Is.Not.Empty, $"{VendingMachineProtoId} spawned with no items.");
        Assert.That(items.First().Amount, Is.EqualTo(5), $"{VendingMachineProtoId} spawned with unexpected item count.");

        // Try to restock with the maintenance panel closed (nothing happens)
        await InteractUsing(RestockBoxProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(5), "Restocked without opening maintenance panel.");

        // Open the maintenance panel
        await InteractUsing(Screw);

        // Try to restock using the wrong restock box (nothing happens)
        await InteractUsing(RestockBoxOtherProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(5), "Restocked with wrong restock box.");

        // Restock the machine
        await InteractUsing(RestockBoxProtoId);

        Assert.That(items.First().Amount, Is.EqualTo(10), "Restocking resulted in unexpected item count.");
    }

    [Test]
    public async Task RepairTest()
    {
        await SpawnTarget(VendingMachineProtoId);

        // Power the vending machine
        await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(1);

        // Break it
        await BreakVendor();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "BUI did not close when vending machine broke.");

        // Make sure we can't open the BUI while it's broken
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), Is.False, "Opened BUI of broken vending machine.");

        // Repair the vending machine
        await InteractUsing(Weld);

        // Make sure the BUI can open now that the machine has been repaired
        await Activate();
        Assert.That(IsUiOpen(VendingMachineUiKey.Key), "Failed to open BUI after repair.");
    }

    private async Task BreakVendor()
    {
        var damageableSys = SEntMan.System<DamageableSystem>();
        Assert.That(TryComp<DamageableComponent>(out var damageableComp), $"{VendingMachineProtoId} does not have DamageableComponent.");
        Assert.That(damageableComp.Damage.GetTotal(), Is.EqualTo(FixedPoint2.Zero), $"{VendingMachineProtoId} started with unexpected damage.");

        // Damage the vending machine to the point that it breaks
        var damageType = ProtoMan.Index(TestDamageType);
        var damage = new DamageSpecifier(damageType, FixedPoint2.New(100));
        await Server.WaitPost(() => damageableSys.TryChangeDamage(SEntMan.GetEntity(Target).Value, damage, ignoreResistances: true));
        await RunTicks(5);
        Assert.That(damageableComp.Damage.GetTotal(), Is.GreaterThan(FixedPoint2.Zero), $"{VendingMachineProtoId} did not take damage.");
    }

    private int CountEntities(string protoId)
    {
        var count = 0;
        var query = SEntMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (!meta.Deleted && meta.EntityPrototype?.ID == protoId)
                count++;
        }

        return count;
    }
}
