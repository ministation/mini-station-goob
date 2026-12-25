// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Contraband.Events;

/// <summary>
/// Raised on a client request to refresh the pallet console.
/// </summary>
[Serializable, NetSerializable]
public sealed class ContrabandPalletAppraiseMessage : BoundUserInterfaceMessage
{
}
