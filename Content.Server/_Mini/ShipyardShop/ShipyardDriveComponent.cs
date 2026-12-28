// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.ShipyardShop;

[RegisterComponent]
public sealed partial class ShipyardDriveComponent : Component
{
    [DataField]
    public int Tier = 1;

    public int Speed => Tier switch
    {
        2 => 40,
        3 => 60,
        _ => 20,
    };

    /// <summary>
    ///     Handling multiplier: higher tiers accelerate, turn and brake faster.
    ///     Tier 2 adds 25%, tier 3 adds 50% on top of the baseline shuttle handling.
    /// </summary>
    public float Maneuverability => Tier switch
    {
        2 => 1.25f,
        3 => 1.5f,
        _ => 1f,
    };
}
