// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.ShipyardShop;

/// <summary>Remembers the armament tier installed on a shuttle grid so repair can restore destroyed turrets.</summary>
[RegisterComponent]
public sealed partial class ShipyardArmamentTierComponent : Component
{
    [DataField]
    public int Tier = 1;
}
