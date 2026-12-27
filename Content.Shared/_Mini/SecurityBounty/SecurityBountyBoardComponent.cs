// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._Mini.SecurityBounty;

/// <summary>
/// Marks a board that lists named warrants for intruders caught in the sector
/// and pays security uplink tokens when a wanted person is turned in.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SecurityBountyBoardComponent : Component
{
    /// <summary>
    /// How close a wanted, cuffed person must be to the board to be turned in.
    /// </summary>
    [DataField]
    public float RedeemRange = 3f;
}
