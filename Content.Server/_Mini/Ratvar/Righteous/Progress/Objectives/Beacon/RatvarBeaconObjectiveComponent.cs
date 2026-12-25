// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Robust.Shared.GameObjects;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Server.RPSX.DarkForces.Ratvar.Righteous.Progress.Objectives.Beacon;

[RegisterComponent]
public sealed partial class RatvarBeaconObjectiveComponent : Component
{
    [DataField]
    public float RequiredCount = 5f;
}
