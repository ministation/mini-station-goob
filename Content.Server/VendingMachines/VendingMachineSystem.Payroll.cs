// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Server.Cargo.Components;
using Content.Server.Spawners.Components;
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
    // Only consumer goods are priced here; department gear and work supplies are free in ExemptVendingPacks.
    private static readonly Dictionary<string, int> PackPrices = new()
    {
        // Clothing and costumes
        ["ClothesMateInventory"] = 10,
        ["WinterDrobeInventory"] = 10,
        ["PrideDrobeInventory"] = 30,
        ["AutoDrobeInventory"] = 40,
        ["MagiVendInventory"] = 60,

        // Drinks
        ["RobustSoftdrinksInventory"] = 5,
        ["BodaInventory"] = 5,
        ["PwrGameInventory"] = 5,
        ["ShamblersJuiceInventory"] = 5,
        ["StarkistInventory"] = 5,
        ["SpaceUpInventory"] = 5,
        ["SodaInventory"] = 5,
        ["DrGibbInventory"] = 5,
        ["SmiteInventory"] = 5,
        ["HotDrinksMachineInventory"] = 40,

        // Food, snacks and sweets
        ["CondimentInventory"] = 5,
        ["SweetToofInventory"] = 30,
        ["ChangInventory"] = 40,
        ["DiscountDansInventory"] = 40,
        ["SolsnackInventory"] = 40,
        ["GetmoreChocolateCorpInventory"] = 45,
        ["SustenanceInventory"] = 45,
        ["WeebVendInventory"] = 45,
        ["FitnessVendInventory"] = 50,
        ["DonutInventory"] = 65,
        ["HotfoodInventory"] = 80,

        // Tobacco, entertainment and miscellaneous
        ["GoodCleanFunInventory"] = 20,
        ["CigaretteMachineInventory"] = 30,
        ["VendomatInventory"] = 80,
    };

    // Department gear, work supplies and service equipment stay free for anyone who can use the machine.
    // Ordinary consumer goods are priced in PackPrices above. Trade post machines charge for everything.
    private static readonly HashSet<string> ExemptVendingPacks = new()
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
        "CigaretteMachineInventoryDeluxe", // NTR and Blueshield corporate store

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
        "SalvageVendorInventory", // Delta-V salvage shop
        "SalvageEquipmentInventory", // future salvage vending machine

        // Service equipment
        "PietyVendInventory",
        "DinnerwareInventory",
        "ChefvendInventory",
        "BoozeOMatInventory",
        "HappyHonkDispenserInventory",
    };

    public override int GetVendPrice(string packId, string itemId, EntityUid? machine = null)
    {
        var tradePost = machine != null && IsTradePostMachine(machine.Value);

        if (!tradePost && machine != null && IsTypanMachine(machine.Value))
            return 0;

        if (!tradePost && ExemptVendingPacks.Contains(packId))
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

    /// <summary>
    /// Trade post vending machines charge credits even for packs that are free on stations.
    /// </summary>
    private bool IsTradePostMachine(EntityUid machine)
    {
        return Transform(machine).GridUid is { } grid &&
               (HasComp<AdventurerOutpostComponent>(grid) || HasComp<TradeStationComponent>(grid));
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
