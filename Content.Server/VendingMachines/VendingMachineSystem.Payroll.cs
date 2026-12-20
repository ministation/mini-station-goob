// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Payroll;
using Content.Shared.Clothing.Components;
using Content.Shared.Interaction;
using Content.Shared.Prototypes;
using Content.Shared.VendingMachines;

namespace Content.Server.VendingMachines;

public sealed partial class VendingMachineSystem
{
    [Dependency] private readonly PayrollSystem _payroll = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly IComponentFactory _componentFactory = default!;

    public const int RegularVendPrice = 5;
    public const int ClothingVendPrice = 10;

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
        "CentDrobeInventory", // CentComm and corporate roles
        "CigaretteMachineInventoryDeluxe", // NTR and Blueshield corporate store
    };

    public override int GetVendPrice(string packId, string itemId)
    {
        if (ExemptVendingPacks.Contains(packId))
            return 0;

        // Spawners such as ClothingRandomSpawner have no ClothingComponent but still sell clothing.
        return itemId.StartsWith("Clothing", StringComparison.Ordinal) ||
               EntityPrototypeHelpers.HasComponent<ClothingComponent>(itemId, PrototypeManager, _componentFactory)
            ? ClothingVendPrice
            : RegularVendPrice;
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

        var price = GetVendPrice(component.PackPrototypeId, entry.ID);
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
