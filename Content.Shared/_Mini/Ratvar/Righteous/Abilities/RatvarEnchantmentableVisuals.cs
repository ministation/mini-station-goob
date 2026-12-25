// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Robust.Shared.Serialization;

namespace Content.Shared.RPSX.DarkForces.Ratvar.Righteous.Abilities;

[Serializable, NetSerializable]
public enum RatvarEnchantmentableVisuals : byte
{
    State
}

[Serializable, NetSerializable]
public enum RatvarEnchantmentableOverlays : byte
{
    None,
    KnockOff,
    Stun,
    Doors,
    Walls,
    Teleport,
    Heal,
    Hidings,
    Confusion,
    ElectricalTouch,
    Swordsman,
    Bloodshed
}
