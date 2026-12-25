// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Shared._NF.Pirate.Components;

/// <summary>
/// Console that redeems completed pirate bounties for doubloons.
/// </summary>
[RegisterComponent]
public sealed partial class PirateBountyRedemptionConsoleComponent : Component
{
    /// <summary>
    /// The sound made when one or more bounties are redeemed.
    /// </summary>
    [DataField]
    public SoundSpecifier AcceptSound = new SoundPathSpecifier("/Audio/Effects/Cargo/ping.ogg");

    /// <summary>
    /// The sound made when bounty redemption is denied (missing resources).
    /// </summary>
    [DataField]
    public SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_two.ogg");

    /// <summary>
    /// The last time a bounty redemption was attempted.
    /// </summary>
    [DataField(serverOnly: true)]
    public TimeSpan LastRedeemAttempt = TimeSpan.Zero;
}
