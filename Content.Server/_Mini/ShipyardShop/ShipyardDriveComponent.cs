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
}
