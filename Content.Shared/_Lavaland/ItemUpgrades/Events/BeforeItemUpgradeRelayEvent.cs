// SPDX-License-Identifier: AGPL-3.0-or-later

﻿namespace Content.Shared._Lavaland.ItemUpgrades.Events;

[ByRefEvent]
public record struct BeforeItemUpgradeRelayEvent(bool Cancelled = false);
