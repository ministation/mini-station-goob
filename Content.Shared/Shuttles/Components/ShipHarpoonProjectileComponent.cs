// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// Flying harpoon bolt. On hitting a movable ship grid it hooks that grid to SourceGrid with a tether.
/// </summary>
[RegisterComponent]
public sealed partial class ShipHarpoonProjectileComponent : Component
{
    public EntityUid SourceGrid;
    public EntityUid SourceHarpoon;
}
