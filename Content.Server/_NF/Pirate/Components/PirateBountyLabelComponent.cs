// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._NF.Pirate.Components;

/// <summary>
/// Marks a container as holding goods for a specific pirate bounty.
/// </summary>
[RegisterComponent]
public sealed partial class PirateBountyLabelComponent : Component
{
    /// <summary>
    /// The ID of the bounty this label corresponds to.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public string Id = string.Empty;

    /// <summary>
    /// Used to prevent recursion in bounty matching.
    /// </summary>
    public bool Calculating;
}
