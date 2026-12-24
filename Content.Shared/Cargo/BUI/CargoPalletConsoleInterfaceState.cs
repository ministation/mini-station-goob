// SPDX-License-Identifier: MIT

using Robust.Shared.Serialization;

namespace Content.Shared.Cargo.BUI;

[NetSerializable, Serializable]
public sealed class CargoPalletConsoleInterfaceState : BoundUserInterfaceState
{
    /// <summary>
    /// estimated apraised value of all the entities on top of pallets on the same grid as the console
    /// </summary>
    public int Appraisal;

    /// <summary>
    /// number of entities on top of pallets on the same grid as the console
    /// </summary>
    public int Count;

    /// <summary>
    /// are the buttons enabled
    /// </summary>
    public bool Enabled;

    /// <summary>
    /// Current market multipliers by category (enum name -> multiplier).
    /// </summary>
    public Dictionary<string, float> MarketRates = new();

    public CargoPalletConsoleInterfaceState(int appraisal, int count, bool enabled, Dictionary<string, float>? marketRates = null)
    {
        Appraisal = appraisal;
        Count = count;
        Enabled = enabled;
        MarketRates = marketRates ?? new();
    }
}
