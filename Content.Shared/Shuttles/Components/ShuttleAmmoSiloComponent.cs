// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// An ammo silo that periodically feeds matching turret ammo items from its storage
/// into anchored shuttle turrets on the same grid while powered.
/// </summary>
[RegisterComponent]
public sealed partial class ShuttleAmmoSiloComponent : Component
{
    [DataField]
    public float RefillInterval = 1f;

    [ViewVariables]
    public TimeSpan NextRefill;
}
