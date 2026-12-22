// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._NF.StationEvents.Components;

/// <summary>
/// Ties this grid's lifecycle to a parent grid.
/// </summary>
[RegisterComponent]
public sealed partial class LinkedLifecycleGridChildComponent : Component
{
    public EntityUid LinkedUid;
}

