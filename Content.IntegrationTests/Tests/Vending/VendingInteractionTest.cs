// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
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
                Is.EqualTo(45), "Machine without a station should keep the regular price.");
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
                Is.EqualTo(45), "Other stations should keep regular prices.");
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
    public async Task PriceRulesTest()
    {
        await SpawnTarget(VendingMachineProtoId);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();

        Assert.Multiple(() =>
        {
            Assert.That(vendingSystem.GetVendPrice("InteractionTestVendingInventory", VendedItemProtoId),
                Is.EqualTo(VendingMachineSystem.DefaultVendPrice), "Unlisted pack should use the default price.");
            Assert.That(vendingSystem.GetVendPrice("GetmoreChocolateCorpInventory", "FoodSnackChocolate"),
                Is.EqualTo(45), "Getmore snacks should follow the cargo restock crate price.");
            Assert.That(vendingSystem.GetVendPrice("ClothesMateInventory", "ClothingUniformJumpsuitColorGrey"),
                Is.EqualTo(10), "ClothesMate clothing should follow the cargo restock crate price.");
            Assert.That(vendingSystem.GetVendPrice("ClothesMateInventory", "ClothingRandomSpawner"),
                Is.EqualTo(10), "Clothing spawners should follow the pack price.");
            Assert.That(vendingSystem.GetVendPrice("WinterDrobeInventory", "ClothingOuterWinterCoat"),
                Is.EqualTo(10), "General winter clothing should stay paid.");
            Assert.That(vendingSystem.GetVendPrice("AutoDrobeInventory", "ClothingUniformJumpsuitClown"),
                Is.EqualTo(40), "Costume clothing should stay paid.");
            Assert.That(vendingSystem.GetVendPrice("PrideDrobeInventory", "ClothingNeckScarfStripedAce"),
                Is.EqualTo(30), "Pride clothing should stay paid.");
            Assert.That(vendingSystem.GetVendPrice("MagiVendInventory", "ClothingHeadHatWizard"),
                Is.EqualTo(60), "MagiVend costumes should stay paid.");
            Assert.That(vendingSystem.GetVendPrice("HotfoodInventory", "FoodSnackAncientBurger"),
                Is.EqualTo(80), "Prepared meals should be priced above snacks.");
            Assert.That(vendingSystem.GetVendPrice("CigaretteMachineInventory", "CigPackGreen"),
                Is.EqualTo(30), "Cigarettes should stay paid.");
            Assert.That(vendingSystem.GetVendPrice("RobustSoftdrinksInventory", "DrinkColaCan"),
                Is.EqualTo(5), "Soft drinks should stay cheap.");
            Assert.That(vendingSystem.GetVendPrice("HappyHonkDispenserInventory", "HappyHonk"),
                Is.EqualTo(0), "Department service machines should be free.");
            Assert.That(vendingSystem.GetVendPrice("ChemVendInventory", "Jug"),
                Is.EqualTo(0), "Chemistry supplies should be free.");
            Assert.That(vendingSystem.GetVendPrice("ChemDrobeInventory", "ClothingUniformJumpsuitChemistry"),
                Is.EqualTo(0), "Department clothing should be free.");
            Assert.That(vendingSystem.GetVendPrice("AmmoVendInventory", "MagazineBoxCaselessRifle"),
                Is.EqualTo(0), "Security gear should stay free.");
            Assert.That(vendingSystem.GetVendPrice("SecTechInventory", "SecurityWhistle"),
                Is.EqualTo(0), "Security gear should stay free.");
            Assert.That(vendingSystem.GetVendPrice("CentDrobeInventory", "ClothingUniformJumpsuitCentcomOfficer"),
                Is.EqualTo(0), "CentComm gear should stay free.");
            Assert.That(vendingSystem.GetVendPrice("PTechInventory", "Paper"),
                Is.EqualTo(0), "Command service machine should stay free.");
        });
    }

    [Test]
    public async Task DepartmentVendingPacksAreFreeTest()
    {
        await SpawnTarget(VendingMachineProtoId);
        var vendingSystem = SEntMan.System<VendingMachineSystem>();

        var freePacks = new[]
        {
            // Department clothing
            "AtmosDrobeInventory",
            "BarDrobeInventory",
            "CargoDrobeInventory",
            "ChefDrobeInventory",
            "ChemDrobeInventory",
            "CuraDrobeInventory",
            "DetDrobeInventory",
            "EngiDrobeInventory",
            "GeneDrobeInventory",
            "HyDrobeInventory",
            "JaniDrobeInventory",
            "LawDrobeInventory",
            "MediDrobeInventory",
            "MiningDrobeInventory",
            "RoboDrobeInventory",
            "SciDrobeInventory",
            "SecDrobeInventory",
            "SyndieDrobeInventory",
            "ViroDrobeInventory",

            // Command and corporate roles
            "CaptainDrobeInventory",
            "CentDrobeInventory",
            "PTechInventory",
            "PTechTypanInventory",

            // Typan department clothing
            "AtmosDrobeTypanInventory",
            "CargoDrobeTypanInventory",
            "ChefDrobeTypanInventory",
            "ClothesMateTypanInventory",
            "EngiDrobeTypanInventory",
            "HyDrobeTypanInventory",
            "MediDrobeTypanInventory",
            "SciDrobeTypanInventory",
            "SecDrobeTypanInventory",
            "SyndieDrobeTypanInventory",

            // Security and special-role gear
            "AmmoVendInventory",
            "SecTechInventory",
            "CigaretteMachineInventoryDeluxe",

            // Chemistry, medical and hydroponics supplies
            "ChemVendInventory",
            "ChemVendInventorySyndicate",
            "NanoMedInventory",
            "NanoMedPlusInventory",
            "NanoMedCivilianInventory",
            "NanoMedCivilianWallInventory",
            "MegaSeedServitorInventory",
            "NutriMaxInventory",

            // Tools, engineering, science and salvage
            "EngiVendInventory",
            "YouToolInventory",
            "TankDispenserEVAInventory",
            "TankDispenserEngineeringInventory",
            "RoboticsInventory",
            "SalvageVendorInventory",
            "SalvageEquipmentInventory",

            // Service equipment
            "PietyVendInventory",
            "DinnerwareInventory",
            "ChefvendInventory",
            "BoozeOMatInventory",
            "HappyHonkDispenserInventory",
        };

        var paidPacks = new[]
        {
            "ClothesMateInventory",
            "WinterDrobeInventory",
            "PrideDrobeInventory",
            "AutoDrobeInventory",
            "MagiVendInventory",
            "RobustSoftdrinksInventory",
            "BodaInventory",
            "PwrGameInventory",
            "ShamblersJuiceInventory",
            "StarkistInventory",
            "SpaceUpInventory",
            "SodaInventory",
            "DrGibbInventory",
            "SmiteInventory",
            "HotDrinksMachineInventory",
            "CondimentInventory",
            "SweetToofInventory",
            "ChangInventory",
            "DiscountDansInventory",
            "SolsnackInventory",
            "GetmoreChocolateCorpInventory",
            "SustenanceInventory",
            "WeebVendInventory",
            "FitnessVendInventory",
            "DonutInventory",
            "HotfoodInventory",
            "GoodCleanFunInventory",
            "CigaretteMachineInventory",
            "VendomatInventory",
        };

        Assert.Multiple(() =>
        {
            foreach (var pack in freePacks)
            {
                Assert.That(vendingSystem.GetVendPrice(pack, VendedItemProtoId), Is.EqualTo(0),
                    $"{pack} carries department gear or work supplies and should be free.");
            }

            foreach (var pack in paidPacks)
            {
                Assert.That(vendingSystem.GetVendPrice(pack, VendedItemProtoId), Is.GreaterThan(0),
                    $"{pack} is a consumer pack and should stay paid.");
            }
        });
    }

    [Test]
    public async Task DepartmentMachineClientPricesTest()
    {
        await SpawnTarget("VendingMachineChemicals");
        var chemVendor = SEntMan.GetEntity(Target.Value);
        var chemState = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, SEntMan.GetComponent<VendingMachineComponent>(chemVendor), null, GameTick.Zero);

        Assert.That(chemState, Is.Not.Null, "ChemVend state should be available.");
        var chemInventory = chemState!.Inventory;
        Assert.That(chemInventory, Is.Not.Empty, "ChemVend should have stock.");
        Assert.Multiple(() =>
        {
            foreach (var (itemId, entry) in chemInventory)
            {
                Assert.That(entry.Price, Is.EqualTo(0),
                    $"Department ChemVend item {itemId} should be free in the client state.");
            }
        });

        await Delete(Target.Value);
        await SpawnTarget("VendingMachineSnack");
        var snackVendor = SEntMan.GetEntity(Target.Value);
        var snackState = (VendingMachineComponentState?) SEntMan.GetComponentState(
            SEntMan.EventBus, SEntMan.GetComponent<VendingMachineComponent>(snackVendor), null, GameTick.Zero);

        Assert.That(snackState, Is.Not.Null, "Snack machine state should be available.");
        var snackInventory = snackState!.Inventory;
        Assert.That(snackInventory, Is.Not.Empty, "Snack machine should have stock.");
        Assert.Multiple(() =>
        {
            foreach (var (itemId, entry) in snackInventory)
            {
                Assert.That(entry.Price, Is.EqualTo(45),
                    $"Consumer item {itemId} should keep its retail price in the client state.");
            }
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
