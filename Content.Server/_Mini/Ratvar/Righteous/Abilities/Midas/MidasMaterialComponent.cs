// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Content.Shared.RPSX.DarkForces.Ratvar.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.RPSX.DarkForces.Ratvar.Righteous.Abilities.Midas;

[RegisterComponent]
public sealed partial class MidasMaterialComponent : Component
{
    [DataField(required: true)]
    public List<ProtoId<RatvarMidasTouchablePrototype>> Targets = new();
}
