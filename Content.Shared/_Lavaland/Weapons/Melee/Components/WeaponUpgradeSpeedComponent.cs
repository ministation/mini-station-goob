// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Robust.Shared.GameStates;

namespace Content.Shared._Lavaland.Weapons.Melee.Components;

/// <summary>
/// Improves attack rate of a melee weapon.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class WeaponUpgradeSpeedComponent : Component
{
    [DataField]
    public float? BonusAttackRate;

    [DataField]
    public float? AttackRateMultiplier;
}
