// SPDX-License-Identifier: AGPL-3.0-or-later

﻿using Content.Shared.Whitelist;

namespace Content.Server._Lavaland.Trigger;

/// <summary>
/// Simple component for blocking actions in some specific scenarios
/// </summary>
[RegisterComponent]
public sealed partial class TriggerBlockerComponent : Component
{
    [DataField]
    public EntityWhitelist? MapWhitelist;

    [DataField]
    public EntityWhitelist? MapBlacklist;
}
