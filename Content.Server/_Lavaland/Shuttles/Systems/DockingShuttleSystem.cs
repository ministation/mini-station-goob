// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Server.Shuttles.Events;
using Content.Server.Station.Systems;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared._Lavaland.Shuttles.Systems;
using Content.Shared._Mini.Typan;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server._Lavaland.Shuttles.Systems;

public sealed class DockingShuttleSystem : SharedDockingShuttleSystem
{
    [Dependency] private readonly DockingConsoleSystem _console = default!;
    [Dependency] private readonly EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DockingShuttleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DockingShuttleComponent, FTLStartedEvent>(OnFTLStarted);
        SubscribeLocalEvent<DockingShuttleComponent, FTLCompletedEvent>(OnFTLCompleted);

        SubscribeLocalEvent<StationGridAddedEvent>(OnStationGridAdded);
        SubscribeLocalEvent<DockingShuttleComponent, ShuttleAddStationEvent>(OnAddStation);
    }

    private void OnMapInit(Entity<DockingShuttleComponent> ent, ref MapInitEvent args)
    {
        // add any whitelisted destinations that it can FTL to
        // since it needs a whitelist, this excludes the station
        var query = EntityQueryEnumerator<FTLDestinationComponent, MapComponent>();
        while (query.MoveNext(out var mapUid, out var dest, out var map))
        {
            if (!dest.Enabled || _whitelist.IsWhitelistFailOrNull(dest.Whitelist, ent))
                continue;

            ent.Comp.Destinations.Add(new DockingDestination()
            {
                Name = Name(mapUid),
                Map = map.MapId
            });
        }

        // Also update all consoles
        var consoleQuery = EntityQueryEnumerator<DockingConsoleComponent>();
        while (consoleQuery.MoveNext(out var uid, out var dest))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            _console.UpdateShuttle((uid, dest));
        }
    }

    private void OnFTLStarted(Entity<DockingShuttleComponent> ent, ref FTLStartedEvent args)
    {
        _console.UpdateConsolesUsing(ent);
    }

    private void OnFTLCompleted(Entity<DockingShuttleComponent> ent, ref FTLCompletedEvent args)
    {
        _console.UpdateConsolesUsing(ent);
    }

    private void OnStationGridAdded(StationGridAddedEvent args)
    {
        var uid = args.GridId;
        if (!TryComp<DockingShuttleComponent>(uid, out var comp))
            return;

        // only add the destination once
        if (comp.Station != null)
            return;

        if (HasComp<TypanStationComponent>(args.Station))
            return;

        if (!TryComp<StationDataComponent>(args.Station, out var data))
            return;

        if (_console.GetStationMainGrid((args.Station, data)) is not { } mainGrid)
            return;

        // add the source station as a destination; the main grid is resolved later from
        // the station itself so a map holding multiple stations cannot hijack the target
        comp.Station = args.Station;
        AddStationDestination(comp, args.Station, Transform(mainGrid).MapID);
    }

    private void OnAddStation(EntityUid uid, DockingShuttleComponent component, ShuttleAddStationEvent args)
    {
        if (component.Station != null)
            return;

        if (HasComp<TypanStationComponent>(args.Station))
            return;

        if (!TryComp<StationDataComponent>(args.Station, out var data))
            return;

        if (_console.GetStationMainGrid((args.Station, data)) is not { } mainGrid)
            return;

        component.Station = args.Station;
        AddStationDestination(component, args.Station, Transform(mainGrid).MapID);
    }

    private void AddStationDestination(DockingShuttleComponent component, EntityUid station, MapId map)
    {
        if (component.Destinations.Any(dest => dest.Map == map))
            return;

        component.Destinations.Add(new DockingDestination
        {
            Name = Name(station),
            Map = map
        });
    }
}

public sealed class ShuttleAddStationEvent : EntityEventArgs
{
    public readonly EntityUid Station;

    public ShuttleAddStationEvent(EntityUid station)
    {
        Station = station;
    }
}
