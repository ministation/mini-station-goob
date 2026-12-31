// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.BUI;

[NetSerializable, Serializable]
public sealed class ShipyardConsoleInterfaceState : BoundUserInterfaceMessage
{
    public readonly int Balance;
    public readonly bool AccessGranted;
    public readonly bool Telecrystals;
    public readonly int SlotsUsed;
    public readonly int SlotLimit;
    public readonly List<ProtoId<VesselPrototype>> Vessels;
    public readonly List<ShipyardOwnedVessel> Owned = new();

    public ShipyardConsoleInterfaceState(int balance, bool accessGranted, List<ProtoId<VesselPrototype>> vessels,
        bool telecrystals = false, int slotsUsed = 0, int slotLimit = 1)
    {
        Balance = balance;
        AccessGranted = accessGranted;
        Telecrystals = telecrystals;
        SlotsUsed = slotsUsed;
        SlotLimit = slotLimit;
        Vessels = vessels;
    }
}

/// <summary>An owned vessel in the player's hangar, either stored on disk or currently deployed.</summary>
[NetSerializable, Serializable]
public sealed class ShipyardOwnedVessel
{
    public readonly ProtoId<VesselPrototype> Vessel;
    public readonly int Slot;
    public readonly bool Deployed;
    public readonly int Damage;
    /// <summary>Share of hull durability lost: 1..100 when damaged, 0 when intact.</summary>
    public readonly int DamagePercent;
    public readonly int RepairCost;
    public readonly int ShieldTier;
    public readonly int ShieldCost;
    public readonly int EngineTier;
    public readonly int EngineCount;
    public readonly int EngineCost;
    public readonly int SellPrice;
    public readonly int ArmamentTier;
    public readonly int ArmamentCount;
    public readonly int ArmamentCost;

    public ShipyardOwnedVessel(ProtoId<VesselPrototype> vessel, int slot, bool deployed, int damage, int repairCost,
        int shieldTier, int shieldCost, int engineTier, int engineCount, int engineCost, int sellPrice,
        int armamentTier = 0, int armamentCount = 0, int armamentCost = 0, int damagePercent = 0)
    {
        Vessel = vessel;
        Slot = slot;
        Deployed = deployed;
        Damage = damage;
        DamagePercent = damagePercent;
        RepairCost = repairCost;
        ShieldTier = shieldTier;
        ShieldCost = shieldCost;
        EngineTier = engineTier;
        EngineCount = engineCount;
        EngineCost = engineCost;
        SellPrice = sellPrice;
        ArmamentTier = armamentTier;
        ArmamentCount = armamentCount;
        ArmamentCost = armamentCost;
    }
}
