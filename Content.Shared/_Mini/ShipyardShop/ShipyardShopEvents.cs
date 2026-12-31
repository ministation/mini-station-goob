// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.ShipyardShop;

/// <summary>Client request to open the lobby shipyard tab and refresh its state.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardShopOpenRequestEvent : EntityEventArgs
{
}

[Serializable, NetSerializable]
public enum ShipyardUpgrade : byte
{
    Shield,
    Engines,
    Armament,
}

[Serializable, NetSerializable]
public sealed class ShipyardUpgradeRequestEvent : EntityEventArgs
{
    public string Vessel { get; }
    public int Slot { get; }
    public ShipyardUpgrade Kind { get; }
    public int TargetTier { get; }
    public int QuotedCost { get; }

    public ShipyardUpgradeRequestEvent(string vessel, int slot, ShipyardUpgrade kind, int targetTier, int quotedCost)
    {
        Vessel = vessel;
        Slot = slot;
        Kind = kind;
        TargetTier = targetTier;
        QuotedCost = quotedCost;
    }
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
    /// <summary>Share of hull durability lost: 1..100 when damaged, 0 when intact.</summary>
    public int DamagePercent { get; }
    public int RepairCost { get; }
    public int ShieldTier { get; }
    public int ShieldCost { get; }
    public int EngineTier { get; }
    public int EngineCount { get; }
    public int EngineCost { get; }
    public int ArmamentTier { get; }
    public int ArmamentCount { get; }
    public int ArmamentCost { get; }

    public ShipyardShopVesselEntry(string vessel, string name, int slot, int damage, int repairCost,
        int shieldTier = 0, int shieldCost = 0, int engineTier = 0, int engineCount = 0, int engineCost = 0,
        int armamentTier = 0, int armamentCount = 0, int armamentCost = 0, int damagePercent = 0)
    {
        Vessel = vessel;
        Name = name;
        Slot = slot;
        Damage = damage;
        DamagePercent = damagePercent;
        RepairCost = repairCost;
        ShieldTier = shieldTier;
        ShieldCost = shieldCost;
        EngineTier = engineTier;
        EngineCount = engineCount;
        EngineCost = engineCost;
        ArmamentTier = armamentTier;
        ArmamentCount = armamentCount;
        ArmamentCost = armamentCost;
    }
}
