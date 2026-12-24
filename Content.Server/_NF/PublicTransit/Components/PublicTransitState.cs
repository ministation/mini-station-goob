// SPDX-License-Identifier: MIT

using Content.Shared._NF.PublicTransit.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.PublicTransit.Components;

public sealed class PublicTransitState
{
    public Dictionary<ProtoId<PublicTransitRoutePrototype>, PublicTransitRoute> Routes = new();
    public bool RoutesCreated;
}

public sealed class PublicTransitRoute(PublicTransitRoutePrototype prototype)
{
    public PublicTransitRoutePrototype Prototype = prototype;
    public SortedList<int, EntityUid> GridStops = new();
    public Dictionary<EntityUid, (int StopOrder, int StopIndex)> StopIndicesByGrid = new();
}
