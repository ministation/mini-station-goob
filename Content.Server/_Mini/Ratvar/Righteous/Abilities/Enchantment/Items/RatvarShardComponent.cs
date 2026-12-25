// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server.RPSX.DarkForces.Ratvar.Righteous.Abilities.Enchantment.Items;

[RegisterComponent]
public sealed partial class RatvarShardComponent : Component
{
    [DataField]
    public string TileId = "FloorBrassFilled";

    [DataField]
    public float ConvertRange = 3f;
}
