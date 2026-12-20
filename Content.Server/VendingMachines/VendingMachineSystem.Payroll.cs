// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Shared._Mini.Typan;
using Content.Shared.Clothing.Components;
using Content.Shared.Interaction;
using Content.Shared.Prototypes;
using Content.Shared.Station;
using Content.Shared.VendingMachines;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    [Dependency] private readonly PayrollSystem _payroll = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedStationSystem _station = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;

    public const int DefaultVendPrice = 60;

    // Retail prices are derived from cargo restock crates: crate cost / items in the pack,
    // roughly doubled. Rounded to 5 credits so the sticker price stays readable.
    private static readonly Dictionary<string, int> PackPrices = new()
    {
        ["CondimentInventory"] = 5,
        ["ClothesMateInventory"] = 10,
        ["AtmosDrobeInventory"] = 10,
        ["BarDrobeInventory"] = 10,
        ["CargoDrobeInventory"] = 10,
        ["ChefDrobeInventory"] = 10,
        ["ChemDrobeInventory"] = 10,
        ["DetDrobeInventory"] = 10,
        ["EngiDrobeInventory"] = 10,
        ["GeneDrobeInventory"] = 10,
        ["HyDrobeInventory"] = 10,
        ["JaniDrobeInventory"] = 10,
        ["LawDrobeInventory"] = 10,
        ["MediDrobeInventory"] = 10,
        ["RoboDrobeInventory"] = 10,
        ["SciDrobeInventory"] = 10,
        ["SecDrobeInventory"] = 10,
        ["ViroDrobeInventory"] = 10,
        ["WinterDrobeInventory"] = 10,
        ["CuraDrobeInventory"] = 10,
        ["AutoDrobeInventory"] = 40,
        ["ClothesMateTypanInventory"] = 20,
        ["PrideDrobeInventory"] = 30,
        ["PietyVendInventory"] = 40,
        ["MagiVendInventory"] = 60,
        ["SyndieDrobeInventory"] = 60,
        ["SyndieDrobeTypanInventory"] = 60,
        ["AtmosDrobeTypanInventory"] = 30,
        ["CargoDrobeTypanInventory"] = 30,
        ["ChefDrobeTypanInventory"] = 30,
        ["EngiDrobeTypanInventory"] = 35,
        ["HyDrobeTypanInventory"] = 30,
        ["MediDrobeTypanInventory"] = 30,
        ["SciDrobeTypanInventory"] = 35,

        // Drinks and cooked food
        ["RobustSoftdrinksInventory"] = 5,
        ["BodaInventory"] = 5,
        ["PwrGameInventory"] = 5,
        ["ShamblersJuiceInventory"] = 5,
        ["StarkistInventory"] = 5,
        ["SpaceUpInventory"] = 5,
        ["SodaInventory"] = 5,
        ["DrGibbInventory"] = 5,
        ["SmiteInventory"] = 5,
        ["GoodCleanFunInventory"] = 20,
        ["ChefvendInventory"] = 20,
        ["BoozeOMatInventory"] = 30,
        ["HotDrinksMachineInventory"] = 40,
        ["ChangInventory"] = 40,
        ["GetmoreChocolateCorpInventory"] = 45,
        ["DonutInventory"] = 65,
        ["HappyHonkDispenserInventory"] = 110,
        ["FitnessVendInventory"] = 50,
        ["HotfoodInventory"] = 80,
        ["SolsnackInventory"] = 40,
        ["SustenanceInventory"] = 45,
        ["WeebVendInventory"] = 45,

        // Medical, chemistry, seeds and supplies
        ["NanoMedInventory"] = 30,
        ["NanoMedPlusInventory"] = 30,
        ["NanoMedCivilianInventory"] = 30,
        ["NanoMedCivilianWallInventory"] = 30,
        ["ChemVendInventory"] = 120,
        ["ChemVendInventorySyndicate"] = 120,
        ["MegaSeedServitorInventory"] = 40,
        ["NutriMaxInventory"] = 45,
        ["TankDispenserEVAInventory"] = 50,
        ["TankDispenserEngineeringInventory"] = 50,

        // Tools, engineering, science and miscellaneous
        ["EngiVendInventory"] = 50,
        ["YouToolInventory"] = 50,
        ["SweetToofInventory"] = 30,
        ["CigaretteMachineInventory"] = 30,
        ["RoboticsInventory"] = 65,
        ["DiscountDansInventory"] = 40,
        ["VendomatInventory"] = 80,
        ["DinnerwareInventory"] = 35,
        ["SalvageEquipmentInventory"] = 100,
    };

    // Special-role gear sold by these packs stays free, regardless of access settings.
    private static readonly HashSet<string> ExemptVendingPacks = new()
    {
        "AmmoVendInventory", // Security
        "SecTechInventory", // Security
        "SecDrobeInventory", // Security
        "SecDrobeTypanInventory", // Typan security
        "DetDrobeInventory", // Security
        "CaptainDrobeInventory", // Command
        "PTechInventory", // Command
        "PTechTypanInventory", // Typan command
        "AtmosDrobeTypanInventory", // Typan service and department clothing
        "CargoDrobeTypanInventory",
        "ChefDrobeTypanInventory",
        "ClothesMateTypanInventory",
        "EngiDrobeTypanInventory",
        "HyDrobeTypanInventory",
        "MediDrobeTypanInventory",
        "SciDrobeTypanInventory",
        "SyndieDrobeTypanInventory",
        "CentDrobeInventory", // CentComm and corporate roles
        "CigaretteMachineInventoryDeluxe", // NTR and Blueshield corporate store
    };

    public override int GetVendPrice(string packId, string itemId, EntityUid? machine = null)
    {
        if (machine != null && IsTypanMachine(machine.Value))
            return 0;

        if (ExemptVendingPacks.Contains(packId))
            return 0;

        if (PackPrices.TryGetValue(packId, out var price))
            return price;

        // Fallback for packs without a cargo restock crate.
        if (itemId.StartsWith("Clothing", StringComparison.Ordinal) ||
            EntityPrototypeHelpers.HasComponent<ClothingComponent>(itemId, PrototypeManager, _componentFactory))
            return 30;

        if (itemId.StartsWith("Food", StringComparison.Ordinal) || itemId.StartsWith("Drink", StringComparison.Ordinal))
            return 50;

        return DefaultVendPrice;
    }

    public bool IsTypanMachine(EntityUid machine)
    {
        return _station.GetOwningStation(machine) is { } station && HasComp<TypanStationComponent>(station);
    }

    public override void AuthorizedVend(EntityUid uid, EntityUid sender, InventoryType type, string itemId, VendingMachineComponent component)
    {
        if (!IsAuthorized(uid, sender, component))
            return;

        if (!_interaction.InRangeUnobstructed(sender, uid))
            return;

        var entry = ValidateVend(uid, type, itemId, sender, component);
        if (entry == null)
            return;

        var price = GetVendPrice(component.PackPrototypeId, entry.ID, uid);
        if (price <= 0)
        {
            TryEjectVendorItem(uid, type, itemId, component.CanShoot, sender, component);
            return;
        }

        // Payment is charged asynchronously; everything that can change in the meantime is re-checked in the deliver callback.
        _payroll.TryPurchase(sender, price, () => DeliverPaidVend(uid, sender, type, itemId));
    }

    private bool DeliverPaidVend(EntityUid uid, EntityUid sender, InventoryType type, string itemId)
    {
        if (!Exists(uid) || !Exists(sender) || !TryComp<VendingMachineComponent>(uid, out var component))
            return false;

        if (!_interaction.InRangeUnobstructed(sender, uid) || !IsAuthorized(uid, sender, component, notify: false))
            return false;

        return TryEjectVendorItem(uid, type, itemId, component.CanShoot, sender, component, notify: false);
    }
}
