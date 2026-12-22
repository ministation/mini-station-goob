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

    public ShipyardConsoleInterfaceState(int balance, bool accessGranted, List<ProtoId<VesselPrototype>> vessels, bool telecrystals = false)
    {
        Balance = balance;
        AccessGranted = accessGranted;
        Telecrystals = telecrystals;
        Vessels = vessels;
    }
}
