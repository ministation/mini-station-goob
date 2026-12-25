// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Numerics;
using Content.Server.GameTicking;
using Content.Server.Screens.Components;
using Content.Shared.TextScreen;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._NF.PublicTransit.Components;
using Content.Shared._NF.PublicTransit.Components;
using Content.Shared._NF.PublicTransit.Prototypes;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared._NF.CCVar;
using Content.Shared._NF.Shuttles;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Robust.Server.GameObjects;

namespace Content.Server._NF.PublicTransit;

/// <summary>
/// Spawns automated public transit buses that travel between the station depot and outpost stops.
/// Adapted from Frontier Station 14 PublicTransit for Mini Station (no sector service, visuals or warp renaming).
/// </summary>
public sealed partial class PublicTransitSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfgManager = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly ShuttleSystem _shuttles = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly IRobustRandom _random = default!;


    public bool Enabled { get; private set; }

    private const float ShuttleSpawnBuffer = 4f;
    private readonly TimeSpan _hyperspaceTimePerRoute = TimeSpan.FromSeconds(10);
    private PublicTransitState _state = new();
    private TimeSpan _nextUpdate = TimeSpan.Zero;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<StationTransitComponent, ComponentStartup>(OnStationStartup);
        SubscribeLocalEvent<StationTransitComponent, ComponentRemove>(OnStationRemove);
        SubscribeLocalEvent<TransitShuttleComponent, FTLTagEvent>(OnShuttleTag);
        SubscribeLocalEvent<BusScheduleComponent, ExaminedEvent>(OnScheduleExamined);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        Enabled = _cfgManager.GetCVar(NFCCVars.PublicTransit);
        _cfgManager.OnValueChanged(NFCCVars.PublicTransit, SetTransit);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _cfgManager.UnsubValueChanged(NFCCVars.PublicTransit, SetTransit);
    }

    private void OnShuttleTag(Entity<TransitShuttleComponent> ent, ref FTLTagEvent args)
    {
        if (args.Handled)
            return;

        args.Tag = ent.Comp.DockTag;
        args.Handled = true;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent args)
    {
        _state = new PublicTransitState();
        _nextUpdate = TimeSpan.Zero;
    }

    private void OnScheduleExamined(Entity<BusScheduleComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(BusScheduleComponent)))
        {
            if (!TryComp(ent, out TransformComponent? xform) || xform.GridUid == null)
            {
                args.PushMarkup(Loc.GetString("bus-schedule-no-bus"));
                return;
            }

            if (TryComp<TransitShuttleComponent>(xform.GridUid, out var transitShuttle))
            {
                PrintBusSchedule(transitShuttle.RouteId, (xform.GridUid.Value, transitShuttle), ref args);
            }
            else if (TryComp<StationTransitComponent>(xform.GridUid, out var stationTransit))
            {
                if (stationTransit.Routes.Count <= 0)
                {
                    args.PushMarkup(Loc.GetString("bus-schedule-no-bus"));
                    return;
                }

                var route = ent.Comp.RouteId;
                if (route == null)
                {
                    route = stationTransit.Routes.First().Key;
                }
                else if (!stationTransit.Routes.ContainsKey(route.Value))
                {
                    args.PushMarkup(Loc.GetString("bus-schedule-no-buses-on-route"));
                    return;
                }

                PrintStationSchedule(route.Value, xform.GridUid.Value, ref args);
            }
            else
            {
                args.PushMarkup(Loc.GetString("bus-schedule-no-bus"));
            }
        }
    }

    private void PrintBusSchedule(ProtoId<PublicTransitRoutePrototype> route, Entity<TransitShuttleComponent> grid, ref ExaminedEvent args)
    {
        if (!_state.Routes.TryGetValue(route, out var routeData)
            || !routeData.StopIndicesByGrid.TryGetValue(grid.Comp.CurrentGrid, out var destInfo))
        {
            args.PushMarkup(Loc.GetString("bus-schedule-no-stops-on-route"));
            return;
        }

        FormattedMessage message = new();
        message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival-header"));

        var arrivalTime = grid.Comp.NextTransfer - _timing.CurTime + routeData.Prototype.TravelTime;
        var maxIndex = routeData.GridStops.Count;
        if (HasComp<FTLComponent>(grid))
        {
            var nextStopArrival = arrivalTime - routeData.Prototype.WaitTime - routeData.Prototype.TravelTime;
            message.PushNewline();
            if (nextStopArrival.TotalSeconds >= 1)
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival", ("station", Name(grid.Comp.CurrentGrid)), ("time", nextStopArrival.ToString(@"hh\:mm\:ss"))));
            else
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival-now", ("station", Name(grid.Comp.CurrentGrid))));
            maxIndex -= 1;
        }

        for (var i = 1; i <= maxIndex; i++)
        {
            var stopUid = routeData.GridStops.Values[(destInfo.StopIndex + i) % routeData.GridStops.Count];

            message.PushNewline();
            if (arrivalTime.TotalSeconds >= 1)
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival", ("station", Name(stopUid)), ("time", arrivalTime.ToString(@"hh\:mm\:ss"))));
            else
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival-now", ("station", Name(stopUid))));
            arrivalTime += routeData.Prototype.TravelTime + routeData.Prototype.WaitTime;
        }
        args.PushMessage(message);
    }

    private void PrintStationSchedule(ProtoId<PublicTransitRoutePrototype> route, EntityUid grid, ref ExaminedEvent args)
    {
        if (!_state.Routes.TryGetValue(route, out var routeData)
            || !routeData.StopIndicesByGrid.TryGetValue(grid, out var destInfo))
        {
            args.PushMarkup(Loc.GetString("bus-schedule-no-buses-on-route"));
            return;
        }

        Entity<TransitShuttleComponent>? nextBusMaybe = null;
        var stopDistance = int.MaxValue;
        var numStops = routeData.StopIndicesByGrid.Count;
        var busQuery = EntityQueryEnumerator<TransitShuttleComponent>();
        while (busQuery.MoveNext(out var busUid, out var busComp))
        {
            if (busComp.RouteId != route)
                continue;

            if (!routeData.StopIndicesByGrid.TryGetValue(busComp.CurrentGrid, out var busInfo))
                continue;

            var distance = (destInfo.StopIndex - busInfo.StopIndex + numStops) % numStops;
            if (distance < stopDistance)
            {
                stopDistance = distance;
                nextBusMaybe = (busUid, busComp);
            }
        }

        if (nextBusMaybe is not { } nextBus)
        {
            args.PushMarkup(Loc.GetString("bus-schedule-no-buses-on-route"));
            return;
        }

        var departureTime = nextBus.Comp.NextTransfer + stopDistance * (routeData.Prototype.TravelTime + routeData.Prototype.WaitTime) - _timing.CurTime;

        FormattedMessage message = new();
        if (departureTime.TotalSeconds >= 1)
            message.AddMarkupPermissive(Loc.GetString("bus-schedule-next-departure", ("bus", Name(nextBus)), ("time", departureTime.ToString(@"hh\:mm\:ss"))));
        else
            message.AddMarkupPermissive(Loc.GetString("bus-schedule-next-departure-now", ("bus", Name(nextBus))));
        message.PushNewline();
        message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival-header"));

        var arrivalTime = departureTime + routeData.Prototype.TravelTime;
        for (var i = 1; i <= routeData.GridStops.Count - 1; i++)
        {
            var stopUid = routeData.GridStops.Values[(destInfo.StopIndex + i) % routeData.GridStops.Count];

            message.PushNewline();
            if (arrivalTime.TotalSeconds >= 1)
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival", ("station", Name(stopUid)), ("time", arrivalTime.ToString(@"hh\:mm\:ss"))));
            else
                message.AddMarkupPermissive(Loc.GetString("bus-schedule-arrival-now", ("station", Name(stopUid))));
            arrivalTime += routeData.Prototype.TravelTime + routeData.Prototype.WaitTime;
        }
        args.PushMessage(message);
    }

    private void OnStationStartup(Entity<StationTransitComponent> ent, ref ComponentStartup args)
    {
        if (Transform(ent).MapID == MapId.Nullspace)
            return;

        foreach (var (routeId, routeIndex) in ent.Comp.Routes)
        {
            if (!_state.Routes.TryGetValue(routeId, out var route))
            {
                if (!_proto.TryIndex(routeId, out var routeProto))
                    continue;
                route = new PublicTransitRoute(routeProto);
                _state.Routes.Add(routeId, route);
            }

            if (route.GridStops.ContainsValue(ent))
                continue;

            var actualRouteIndex = routeIndex;
            while (!route.GridStops.TryAdd(actualRouteIndex, ent))
                actualRouteIndex++;

            CalculateGridIndices(route);
        }

        if (!_state.RoutesCreated)
            _nextUpdate = _timing.CurTime;
    }

    private void CalculateGridIndices(PublicTransitRoute route)
    {
        route.StopIndicesByGrid.Clear();
        var index = 0;
        foreach (var stop in route.GridStops)
            route.StopIndicesByGrid[stop.Value] = (stop.Key, index++);
    }

    private void OnStationRemove(Entity<StationTransitComponent> ent, ref ComponentRemove args)
    {
        foreach (var route in _state.Routes.Values)
        {
            var index = route.GridStops.IndexOfValue(ent);
            if (index != -1)
                route.GridStops.RemoveAt(index);

            CalculateGridIndices(route);
        }

        // Data-driven stops disappear with their grids (round cleanup, recycled test pairs):
        // reset so the next map can set up routes and spawn buses again.
        if (!_state.Routes.Values.Any(route => route.GridStops.Count > 0))
        {
            _state = new PublicTransitState();
            _nextUpdate = _timing.CurTime;
        }
    }

    private bool TryGetNextStop(PublicTransitRoute route, EntityUid currentGrid, out EntityUid nextGrid)
    {
        nextGrid = EntityUid.Invalid;
        if (route.GridStops.Count <= 0)
            return false;

        var currentIndex = route.GridStops.IndexOfValue(currentGrid);
        nextGrid = route.GridStops.Values[(currentIndex + 1) % route.GridStops.Count];
        return true;
    }

    private void SetDeparture(EntityUid bus, TransitShuttleComponent transit, TimeSpan departure)
    {
        transit.NextTransfer = departure;
        var children = Transform(bus).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (!HasComp<ScreenComponent>(child))
                continue;

            _appearance.SetData(child, TextScreenVisuals.ScreenText, ShuttleTimerMasks.ETD);
            _appearance.SetData(child, TextScreenVisuals.TargetTime, departure);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (!Enabled)
            return;

        var curTime = _timing.CurTime;
        if (curTime < _nextUpdate)
            return;


        if (!_state.RoutesCreated)
        {
            _nextUpdate = curTime + TimeSpan.FromSeconds(1);
            if (CanSetup())
                SetupPublicTransit();
            return;
        }

        _nextUpdate = curTime + TimeSpan.FromSeconds(2);
        var query = EntityQueryEnumerator<TransitShuttleComponent, ShuttleComponent>();
        while (query.MoveNext(out var uid, out var comp, out var shuttle))
        {
            if (comp.NextTransfer > curTime)
                continue;

            if (!_state.Routes.TryGetValue(comp.RouteId, out var route))
                continue;

            // Mini: the bus must not leave while FTL is still active (in flight or recharging),
            // otherwise the rejected leg would skip a stop and the bus would jump back to the
            // same grid.
            if (HasComp<FTLComponent>(uid))
                continue;

            if (!TryGetNextStop(route, comp.CurrentGrid, out var nextGrid))
                continue;

            var hyperspaceTime = MathF.Max(0.0f, (float)route.Prototype.TravelTime.TotalSeconds - _shuttles.DefaultStartupTime);
            _shuttles.FTLToDock(uid, shuttle, nextGrid, startupTime: _shuttles.DefaultStartupTime, hyperspaceTime: hyperspaceTime, priorityTag: comp.DockTag);
            if (!HasComp<FTLComponent>(uid))
                continue;

            comp.CurrentGrid = nextGrid;
            SetDeparture(uid, comp, curTime + route.Prototype.TravelTime + route.Prototype.WaitTime);
        }
    }

    private bool CanSetup()
    {
        if (_state.Routes.Values.All(route => route.GridStops.Count <= 0))
            return false;

        var depotQuery = EntityQueryEnumerator<StationBusDepotComponent>();
        while (depotQuery.MoveNext(out var depotStation, out _))
        {
            if (!TryComp<StationDataComponent>(depotStation, out var stationData))
                continue;
            if (_station.GetLargestGrid((depotStation, stationData)) != null)
                return true;
        }

        return false;
    }

    private void SetTransit(bool value)
    {
        Enabled = value;

        if (!Enabled)
        {
            var shuttleQuery = AllEntityQuery<TransitShuttleComponent>();
            while (shuttleQuery.MoveNext(out var uid, out _))
                QueueDel(uid);

            _state.RoutesCreated = false;
            _nextUpdate = _timing.CurTime;
        }
    }

    private void SetupPublicTransit()
    {
        var busesByRoute = new Dictionary<ProtoId<PublicTransitRoutePrototype>, List<EntityUid>>();
        var query = EntityQueryEnumerator<TransitShuttleComponent>();
        while (query.MoveNext(out var ent, out var transit))
        {
            if (!busesByRoute.TryGetValue(transit.RouteId, out var list))
            {
                list = new List<EntityUid>();
                busesByRoute[transit.RouteId] = list;
            }
            list.Add(ent);
        }

        foreach (var route in _state.Routes.Values)
            route.GridStops.Remove(0);

        EntityUid? depotGrid = null;
        var busDepotEnumerator = EntityQueryEnumerator<StationBusDepotComponent>();
        while (busDepotEnumerator.MoveNext(out var depotStation, out _))
        {
            if (!TryComp<StationDataComponent>(depotStation, out var stationData))
                continue;

            depotGrid = _station.GetLargestGrid((depotStation, stationData));
            if (depotGrid == null)
                continue;

            var transit = EnsureComp<StationTransitComponent>(depotGrid.Value);
            transit.Routes.Clear();
            foreach (var route in _state.Routes.Values)
            {
                if (route.GridStops.Count <= 0)
                    continue;

                route.GridStops.Add(0, depotGrid.Value);
                transit.Routes[route.Prototype.ID] = 0;
                CalculateGridIndices(route);
            }
            break;
        }

        if (depotGrid == null)
        {
            _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(2);
            return;
        }


        var shuttleOffset = 500.0f;
        var dummyMapUid = _map.CreateMap(out var dummyMap);
        var initialHyperspaceTime = _hyperspaceTimePerRoute;
        var createdAny = false;

        foreach (var route in _state.Routes.Values)
        {
            if (route.GridStops.Count <= 0)
                continue;

            var numBuses = busesByRoute.TryGetValue(route.Prototype.ID, out var routeBuses) ? routeBuses.Count : 0;
            var neededBuses = 1;
            if (route.Prototype.StationsPerBus > 0)
                neededBuses += route.GridStops.Count / route.Prototype.StationsPerBus;

            if (numBuses >= neededBuses)
                continue;

            var routeHopTime = route.Prototype.WaitTime + route.Prototype.TravelTime;
            var initialTravelTime = TimeSpan.FromSeconds(_shuttles.DefaultStartupTime +
                MathF.Max((float)initialHyperspaceTime.TotalSeconds, _shuttles.DefaultArrivalTime));

            while (numBuses < neededBuses)
            {
                var busProto = _random.Pick(route.Prototype.BusVessels);
                if (!_proto.TryIndex(busProto, out var busVessel))
                {
                    Log.Error($"Public transit route {route.Prototype.ID} references missing bus vessel {busProto}.");
                    break;
                }

                if (!_loader.TryLoadGrid(dummyMap, busVessel.ShuttlePath, out var shuttleMaybe, offset: new Vector2(shuttleOffset, 1f))
                    || shuttleMaybe is not { } shuttleEnt
                    || !TryComp<MapGridComponent>(shuttleEnt, out var mapGrid))
                {
                    break;
                }

                var shuttleComp = EnsureComp<ShuttleComponent>(shuttleEnt);
                shuttleOffset += mapGrid.LocalAABB.Width + ShuttleSpawnBuffer;

                var transitComp = EnsureComp<TransitShuttleComponent>(shuttleEnt.Owner);
                transitComp.RouteId = route.Prototype.ID;
                transitComp.DockTag = route.Prototype.DockTag;
                // Mini: the stop wait time is shorter than the default FTL cooldown, which made
                // the bus skip every second leg. The bus does not need a recharge delay.
                var drive = EnsureComp<FTLDriveComponent>(shuttleEnt.Owner);
                drive.Data.CooldownTime = 0f;
                Dirty(shuttleEnt.Owner, drive);
                var busSuffix = (char)('A' + numBuses);
                EnsureComp<PreventPilotComponent>(shuttleEnt.Owner);

                var shuttleName = Loc.GetString("public-transit-shuttle-name", ("number", route.Prototype.RouteNumber), ("suffix", busSuffix));
                _meta.SetEntityName(shuttleEnt.Owner, shuttleName);

                var relativePosition = (float)(numBuses * route.GridStops.Count) / neededBuses;
                var relativeIndex = (int)MathF.Ceiling(relativePosition) % route.GridStops.Count;
                var extraTime = (MathF.Ceiling(relativePosition) - relativePosition) * routeHopTime;

                var nextGrid = route.GridStops.Values[relativeIndex];
                _shuttles.FTLToDock(shuttleEnt, shuttleComp, nextGrid, hyperspaceTime: (float)initialHyperspaceTime.TotalSeconds, priorityTag: transitComp.DockTag);
                transitComp.CurrentGrid = nextGrid;
                SetDeparture(shuttleEnt.Owner, transitComp,
                    _timing.CurTime + route.Prototype.WaitTime + extraTime + initialTravelTime);

                numBuses++;
                createdAny = true;
            }

            initialHyperspaceTime += _hyperspaceTimePerRoute;
        }

        if (createdAny)
        {
            var timer = AddComp<TimedDespawnComponent>(dummyMapUid);
            timer.Lifetime = (float)initialHyperspaceTime.TotalSeconds + 10f;
            _state.RoutesCreated = true;
        }
        else
        {
            QueueDel(dummyMapUid);
            _state.RoutesCreated = true;
        }

        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(2);
    }
}
