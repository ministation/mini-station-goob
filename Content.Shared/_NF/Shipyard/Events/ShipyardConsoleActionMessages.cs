// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

/// <summary>Client request to sell an owned shuttle, stored or deployed, for the quoted price.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleSellMessage : BoundUserInterfaceMessage
{
    public readonly ProtoId<VesselPrototype> Vessel;
    public readonly int Slot;
    public readonly int QuotedPrice;

    public ShipyardConsoleSellMessage(ProtoId<VesselPrototype> vessel, int slot, int quotedPrice)
    {
        Vessel = vessel;
        Slot = slot;
        QuotedPrice = quotedPrice;
    }
}

/// <summary>Client request to repair an owned shuttle for the quoted cost.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleRepairMessage : BoundUserInterfaceMessage
{
    public readonly ProtoId<VesselPrototype> Vessel;
    public readonly int Slot;
    public readonly int QuotedCost;

    public ShipyardConsoleRepairMessage(ProtoId<VesselPrototype> vessel, int slot, int quotedCost)
    {
        Vessel = vessel;
        Slot = slot;
        QuotedCost = quotedCost;
    }
}

/// <summary>Client request to install an upgrade on an owned shuttle for the quoted cost.</summary>
[Serializable, NetSerializable]
public sealed class ShipyardConsoleUpgradeMessage : BoundUserInterfaceMessage
{
    public readonly ProtoId<VesselPrototype> Vessel;
    public readonly int Slot;
    public readonly ShipyardUpgrade Kind;
    public readonly int TargetTier;
    public readonly int QuotedCost;

    public ShipyardConsoleUpgradeMessage(ProtoId<VesselPrototype> vessel, int slot, ShipyardUpgrade kind,
        int targetTier, int quotedCost)
    {
        Vessel = vessel;
        Slot = slot;
        Kind = kind;
        TargetTier = targetTier;
        QuotedCost = quotedCost;
    }
}
