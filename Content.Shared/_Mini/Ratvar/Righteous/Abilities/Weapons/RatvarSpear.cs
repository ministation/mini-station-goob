// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Content.Shared.Actions;

namespace Content.Shared.RPSX.DarkForces.Ratvar.Righteous.Abilities.Weapons;

public sealed partial class RatvarSpearElectricalTouchEvent : InstantActionEvent, IRatvarAbilityRelay
{
    public TimeSpan UseTime { get; set; } = TimeSpan.FromSeconds(5);
}

public sealed partial class RatvarSpearConfusionEvent : InstantActionEvent, IRatvarAbilityRelay
{
    public TimeSpan UseTime { get; set; } = TimeSpan.FromSeconds(5);
}
