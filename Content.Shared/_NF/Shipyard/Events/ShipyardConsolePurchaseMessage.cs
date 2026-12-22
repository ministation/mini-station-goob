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

    public ShipyardConsolePurchaseMessage(ProtoId<VesselPrototype> vessel, bool recall = false)
    {
        Vessel = vessel;
        Recall = recall;
    }
}
