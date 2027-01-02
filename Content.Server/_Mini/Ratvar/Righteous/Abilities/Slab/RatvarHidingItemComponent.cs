// SPDX-License-Identifier: LicenseRef-tgstation-1.0

﻿using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server.RPSX.DarkForces.Ratvar.Righteous.Abilities.Slab;

[RegisterComponent]
public sealed partial class RatvarHidingItemComponent : Component
{
    [DataField]
    public EntityUid? OriginalItem;
}
