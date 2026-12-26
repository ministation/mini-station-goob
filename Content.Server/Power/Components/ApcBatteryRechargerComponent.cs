// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server.Power.Components;

/// <summary>
/// Recharges a battery self-recharger only while the entity's APC receiver is powered.
/// </summary>
[RegisterComponent]
public sealed partial class ApcBatteryRechargerComponent : Component
{
    [DataField]
    public float RechargeRate = 500f;
}
