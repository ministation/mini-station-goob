// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.ShipyardShop;

/// <summary>Client request to open the lobby shipyard tab and refresh its state.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardShopOpenRequestEvent : EntityEventArgs
{
}

/// <summary>Client request to repair a stored vessel slot.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardShopRepairRequestEvent : EntityEventArgs
{
    public string Vessel { get; }
    public int Slot { get; }

    public ShipyardShopRepairRequestEvent(string vessel, int slot)
    {
        Vessel = vessel;
        Slot = slot;
    }
}

[Serializable, NetSerializable]
public sealed class ShipyardShopStateEvent : EntityEventArgs
{
    public int Credits { get; }
    public List<ShipyardShopVesselEntry> Vessels { get; }
    public string? Message { get; }
    public bool Success { get; }

    public ShipyardShopStateEvent(int credits, List<ShipyardShopVesselEntry> vessels, string? message = null, bool success = false)
    {
        Credits = credits;
        Vessels = vessels;
        Message = message;
        Success = success;
    }
}

/// <summary>A ship stored in the player's shipyard hangar.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardShopVesselEntry
{
    public string Vessel { get; }
    public string Name { get; }
    public int Slot { get; }
    public int Damage { get; }
    public int RepairCost { get; }

    public ShipyardShopVesselEntry(string vessel, string name, int slot, int damage, int repairCost)
    {
        Vessel = vessel;
        Name = name;
        Slot = slot;
        Damage = damage;
        RepairCost = repairCost;
    }
}
