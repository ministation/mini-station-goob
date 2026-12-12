// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.Ranching.Components;

namespace Content.Shared._Mini.Ranching.Events;

/// <summary>
/// Raised on the mob when attempting to lay an egg
/// </summary>
/// <param name="Mob">The mob that is laying the egg</param>
[ByRefEvent]
public record struct RanchingEggLayAttemptEvent(Entity<RanchingEggLayerComponent> Mob);
