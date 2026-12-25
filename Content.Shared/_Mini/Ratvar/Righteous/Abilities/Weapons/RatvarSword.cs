// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Content.Shared.Actions;

namespace Content.Shared.RPSX.DarkForces.Ratvar.Righteous.Abilities.Weapons;

public sealed partial class RatvarSwordSwordsmanEvent : InstantActionEvent, IRatvarAbilityRelay
{
    public TimeSpan UseTime { get; set; } = TimeSpan.FromSeconds(8);
}


public sealed partial class RatvarSwordBloodshedEvent : InstantActionEvent, IRatvarAbilityRelay
{
    public TimeSpan UseTime { get; set; } = TimeSpan.FromSeconds(6);
}
