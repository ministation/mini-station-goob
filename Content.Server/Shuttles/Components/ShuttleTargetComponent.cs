// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server.Shuttles.Components;

/// <summary>One pilot owns the battery of a grid. Never persist a live fire order.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ShuttleTargetComponent : Component
{
    public EntityUid Pilot;
    public EntityUid Console;
    public EntityUid Target;
    public bool Fire;
    public int Guns;
}
