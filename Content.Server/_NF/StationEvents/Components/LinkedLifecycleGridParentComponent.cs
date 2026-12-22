// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._NF.StationEvents.Components;

/// <summary>
/// Ties the lifecycle of grids split from this grid to this grid.
/// </summary>
[RegisterComponent]
public sealed partial class LinkedLifecycleGridParentComponent : Component
{
    public HashSet<EntityUid> LinkedEntities = new();
}

