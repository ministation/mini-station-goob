// SPDX-License-Identifier: AGPL-3.0-or-later

﻿namespace Content.Shared.RPSX.DarkForces.Ratvar.Righteous.Abilities;

public interface IRatvarAbilityRelay
{
    TimeSpan UseTime { get; set; }
}

public sealed partial class RatvarAbilityWrapper<TEvent> : EntityEventArgs
{
    public TEvent Args;

    public RatvarAbilityWrapper(TEvent args)
    {
        Args = args;
    }
}
