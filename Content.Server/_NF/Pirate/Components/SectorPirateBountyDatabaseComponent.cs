// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Pirate;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._NF.Pirate.Components;

/// <summary>
/// Stores all active pirate bounties for the outpost.
/// </summary>
[RegisterComponent]
public sealed partial class SectorPirateBountyDatabaseComponent : Component
{
    /// <summary>
    /// Maximum amount of bounties the outpost can have.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public int MaxBounties = 6;

    /// <summary>
    /// A list of all the bounties currently active for the outpost.
    /// </summary>
    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public List<PirateBountyData> Bounties = new();

    /// <summary>
    /// Used to determine unique order IDs.
    /// </summary>
    [DataField]
    public int TotalBounties;

    /// <summary>
    /// The time at which players will be able to skip the next bounty.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    public TimeSpan NextSkipTime = TimeSpan.Zero;

    /// <summary>
    /// The time between skipping accepted bounties.
    /// </summary>
    [DataField]
    public TimeSpan SkipDelay = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The time between cancelling unaccepted bounties.
    /// </summary>
    [DataField]
    public TimeSpan CancelDelay = TimeSpan.FromMinutes(30);
}
