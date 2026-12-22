// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.BUI;

[NetSerializable, Serializable]
public sealed class ShipyardConsoleInterfaceState : BoundUserInterfaceMessage
{
    public readonly HashSet<string> Stored = new();
    public readonly HashSet<string> Deployed = new();
    public readonly int Balance;
    public readonly bool AccessGranted;
    public readonly bool Telecrystals;
    public readonly List<ProtoId<VesselPrototype>> Vessels;
    public readonly List<ShipyardVesselAvailability> Availability = new();

    public ShipyardConsoleInterfaceState(int balance, bool accessGranted, List<ProtoId<VesselPrototype>> vessels, bool telecrystals = false)
    {
        Balance = balance;
        AccessGranted = accessGranted;
        Telecrystals = telecrystals;
        Vessels = vessels;
    }
}

[NetSerializable, Serializable]
public sealed class ShipyardVesselAvailability
{
    public readonly ProtoId<VesselPrototype> Vessel;
    public readonly int Stored;
    public readonly int Deployed;
    public readonly int Limit;
    public readonly bool CanPurchase;

    public ShipyardVesselAvailability(ProtoId<VesselPrototype> vessel, int stored, int deployed, int limit,
        bool canPurchase)
    {
        Vessel = vessel;
        Stored = stored;
        Deployed = deployed;
        Limit = limit;
        CanPurchase = canPurchase;
    }
}
