// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Server._NF.Cargo.Components;

/// <summary>
/// Marks an item as matching a pirate bounty entry. Each item can match at most one entry ID.
/// </summary>
[RegisterComponent]
public sealed partial class PirateBountyItemComponent : Component
{
    /// <summary>
    /// The ID of the bounty entry to match.
    /// </summary>
    [IdDataField]
    public string ID = string.Empty;
}
