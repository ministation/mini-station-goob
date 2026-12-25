// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Contraband.Events;

/// <summary>
/// Raised on a client request to sell items on the pallets.
/// </summary>
[Serializable, NetSerializable]
public sealed class ContrabandPalletSellMessage : BoundUserInterfaceMessage
{
}
