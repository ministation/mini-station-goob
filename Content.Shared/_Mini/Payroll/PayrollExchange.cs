// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Payroll;

/// <summary>
/// Conversion rules for topping up payroll wallets with donation coins.
/// </summary>
public static class PayrollExchange
{
    public const int CreditsPerCoin = 100;
    public const int CoinsPerTelecrystal = 10;
    public const int MinCredits = CreditsPerCoin;
    public const int MaxCredits = 100_000;
    public const int MaxTelecrystals = 100;

    public static bool TryCreditsCost(int credits, out int coins)
    {
        coins = 0;
        if (credits < MinCredits || credits > MaxCredits || credits % CreditsPerCoin != 0)
            return false;

        coins = credits / CreditsPerCoin;
        return true;
    }

    public static bool TryTelecrystalsCost(int telecrystals, out int coins)
    {
        coins = 0;
        if (telecrystals < 1 || telecrystals > MaxTelecrystals)
            return false;

        coins = telecrystals * CoinsPerTelecrystal;
        return true;
    }
}
