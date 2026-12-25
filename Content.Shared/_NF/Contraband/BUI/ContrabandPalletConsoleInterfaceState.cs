// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._NF.Contraband.BUI;

[NetSerializable, Serializable]
public sealed class ContrabandPalletConsoleInterfaceState : BoundUserInterfaceState
{
    /// <summary>
    /// Estimated appraised value of all contraband on pallets on the same grid as the console.
    /// </summary>
    public int Appraisal;

    /// <summary>
    /// Number of contraband entities on pallets on the same grid as the console.
    /// </summary>
    public int Count;

    /// <summary>
    /// Whether the buttons are enabled.
    /// </summary>
    public bool Enabled;

    public ContrabandPalletConsoleInterfaceState(int appraisal, int count, bool enabled)
    {
        Appraisal = appraisal;
        Count = count;
        Enabled = enabled;
    }
}
