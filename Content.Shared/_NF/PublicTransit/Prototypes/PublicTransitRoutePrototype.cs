// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.PublicTransit.Prototypes;

[Prototype]
public sealed partial class PublicTransitRoutePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public int RouteNumber { get; private set; } = default!;

    [DataField]
    public int StationsPerBus { get; private set; } = 0;

    [DataField]
    public TimeSpan TravelTime { get; private set; } = TimeSpan.FromSeconds(80);

    [DataField]
    public TimeSpan WaitTime { get; private set; } = TimeSpan.FromSeconds(60);

    [DataField]
    public string? DockTag { get; private set; } = null;

    [DataField]
    public EntProtoId? SignEntity { get; private set; } = null;

    [DataField(required: true)]
    public List<ProtoId<VesselPrototype>> BusVessels { get; private set; } = default!;

    [DataField]
    public Color LiveryColor { get; private set; } = default!;
}
