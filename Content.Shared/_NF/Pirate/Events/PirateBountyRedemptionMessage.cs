// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Pirate.Events;

/// <summary>
/// Raised on a client request to redeem pirate bounties.
/// </summary>
[Serializable, NetSerializable]
public sealed class PirateBountyRedemptionMessage : BoundUserInterfaceMessage
{
    public PirateBountyRedemptionMessage()
    {
    }
}
