// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Market.BUI;

[NetSerializable, Serializable]
public sealed class MarketConsoleInterfaceState : BoundUserInterfaceState
{
    /// <summary>
    /// The market modifier to apply on to the price.
    /// 0.1 makes prices 10% of their original value.
    /// </summary>
    public float MarketModifier;

    /// <summary>
    /// Data to display
    /// </summary>
    public List<MarketData> MarketDataList;

    /// <summary>
    /// The currently stored cart data
    /// </summary>
    public List<MarketData> CartDataList;

    /// <summary>
    /// The sum of the current cart
    /// </summary>
    public int CartBalance;

    /// <summary>
    /// are the buttons enabled
    /// </summary>
    public bool Enabled;

    /// <summary>
    /// The cost of one transaction.
    /// </summary>
    public int TransactionCost;

    /// <summary>
    /// The total amount of entities in the cart.
    /// </summary>
    public int CartEntities;

    public MarketConsoleInterfaceState(float marketModifier, List<MarketData> marketDataList, List<MarketData> cartDataList, int cartBalance, bool enabled, int transactionCost, int cartEntities)
    {
        MarketModifier = marketModifier;
        MarketDataList = marketDataList;
        CartDataList = cartDataList;
        CartBalance = cartBalance;
        Enabled = enabled;
        TransactionCost = transactionCost;
        CartEntities = cartEntities;
    }
}