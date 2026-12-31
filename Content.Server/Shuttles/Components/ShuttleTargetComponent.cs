// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server.Shuttles.Components;

/// <summary>One pilot owns the battery of a grid. Never persist a live fire order.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class ShuttleTargetComponent : Component
{
    public EntityUid Pilot;
    public EntityUid Console;
    public EntityUid? Target;
    public MapCoordinates? Point;
    public bool Fire;
    public int Guns;
    /// <summary>Local position on the target grid being aimed at, if retargeted onto intact structures.</summary>
    public Vector2? AimLocal;
    public TimeSpan NextAimCheck;
}
