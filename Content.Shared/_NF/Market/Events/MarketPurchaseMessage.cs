// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Market.Events;

/// <summary>
///     When the player purchases an item from the market, this message is sent.
/// </summary>
[Serializable, NetSerializable]
public sealed class MarketPurchaseMessage : BoundUserInterfaceMessage
{
}