// SPDX-License-Identifier: MIT

using Content.Shared._NF.PublicTransit.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.PublicTransit.Components;

/// <summary>
/// Added to a grid to make it act as an automated public transit bus.
/// </summary>
[RegisterComponent]
public sealed partial class TransitShuttleComponent : Component
{
    /// <summary>Grid the bus is currently at or travelling to.</summary>
    [DataField]
    public EntityUid CurrentGrid;

    /// <summary>Time when the bus should leave for its next stop.</summary>
    [DataField]
    public TimeSpan NextTransfer;

    /// <summary>Priority dock tag used by this bus route.</summary>
    [DataField]
    public string? DockTag;

    /// <summary>Route serviced by this bus.</summary>
    [DataField]
    public ProtoId<PublicTransitRoutePrototype> RouteId;
}

/// <summary>Marks a grid as a bus stop on the listed routes.</summary>
[RegisterComponent]
public sealed partial class StationTransitComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<PublicTransitRoutePrototype>, int> Routes = new();
}

/// <summary>Makes the owning station the depot (stop 0) for all bus routes.</summary>
[RegisterComponent]
public sealed partial class StationBusDepotComponent : Component
{
}

/// <summary>Marks a wall schedule as belonging to a particular bus route.</summary>
[RegisterComponent]
public sealed partial class BusScheduleComponent : Component
{
    [DataField]
    public ProtoId<PublicTransitRoutePrototype>? RouteId;
}
