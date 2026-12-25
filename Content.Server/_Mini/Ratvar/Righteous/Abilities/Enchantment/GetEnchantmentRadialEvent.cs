// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Robust.Shared.GameObjects;

namespace Content.Server.RPSX.DarkForces.Ratvar.Righteous.Abilities.Enchantment;

[ByRefEvent]
public record struct GetEnchantmentRadialEvent(EntityUid Performer);
