// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._NF.Shipyard.Events;

[Serializable, NetSerializable]
public sealed class ShipyardConsolePurchaseMessage : BoundUserInterfaceMessage
{
    public readonly ProtoId<VesselPrototype> Vessel;

    public readonly bool Recall;

    /// <summary>
    ///     Owned hangar slot for recall/return actions, or -1 to pick the first suitable slot.
    /// </summary>
    public readonly int Slot;

    public ShipyardConsolePurchaseMessage(ProtoId<VesselPrototype> vessel, bool recall = false, int slot = -1)
    {
        Vessel = vessel;
        Recall = recall;
        Slot = slot;
    }
}
