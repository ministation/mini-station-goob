// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using Content.Server.Screens.Components;
using Content.Shared.TextScreen;
using System.Numerics;
using System.Linq;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Server._NF.PublicTransit.Components;
using Content.Shared.CCVar;
using Content.Shared._NF.PublicTransit.Components;
using Content.Shared._NF.PublicTransit.Prototypes;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared._NF.Shuttles;
using Content.Shared.Station.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF;

[TestFixture]
public sealed class PublicTransitTest
{
    [Test]
    public async Task TransitPrototypesAndMapsLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            var spawnRoute = protoMan.Index<PublicTransitRoutePrototype>("SpawnPoints");
            Assert.That(spawnRoute.DockTag, Is.EqualTo("DockTransit"));
            var tradeRoute = protoMan.Index<PublicTransitRoutePrototype>("TradeExpress");
            Assert.That(tradeRoute.DockTag, Is.EqualTo("DockTransitTradeExpress"));

            foreach (var id in new[] { "Cheetah", "McBus", "Alleycat" })
            {
                var vessel = protoMan.Index<VesselPrototype>(id);
                Assert.That(vessel.Group, Is.EqualTo(VesselGroup.Custom), $"{id} must not be sold in shipyards");
                Assert.That(vessel.ShuttlePath.ToString(), Does.StartWith("/Maps/_NF/Shuttles/Bus/"), $"{id} should point at a bus map");
            }

            // Bus maps must load cleanly and contain their transit schedule and docking airlocks.
            foreach (var path in new[] { "/Maps/_NF/Shuttles/Bus/cheetah.yml", "/Maps/_NF/Shuttles/Bus/mcbus.yml", "/Maps/_NF/Shuttles/Bus/alleycat.yml" })
            {
                mapSystem.CreateMap(out var mapId);
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, $"Failed to load {path}");
                Assert.That(entMan.HasComponent<ShuttleComponent>(grid!.Value.Owner), Is.True, $"{path} must be a shuttle grid");

                var schedules = 0;
                var transitDocks = 0;
                var busScheduleQuery = entMan.EntityQueryEnumerator<BusScheduleComponent, TransformComponent>();
                while (busScheduleQuery.MoveNext(out _, out _, out var xform))
                {
                    if (xform.GridUid == grid.Value.Owner)
                        schedules++;
                }

                var dockQuery = entMan.EntityQueryEnumerator<PriorityDockComponent, TransformComponent>();
                while (dockQuery.MoveNext(out _, out var priority, out var xform))
                {
                    if (xform.GridUid == grid.Value.Owner && priority.Matches("DockTransit"))
                        transitDocks++;
                }

                Assert.That(schedules, Is.GreaterThan(0), $"{path} must have a bus schedule");
                Assert.That(transitDocks, Is.GreaterThan(0), $"{path} must have a transit airlock");
                mapSystem.DeleteMap(mapId);
            }

            // Outpost maps must keep transit airlocks and bus schedules after the map edits.
            var outposts = new Dictionary<string, string>
            {
                ["/Maps/_NF/POI/lodge.yml"] = "DockTransit",
                ["/Maps/_NF/POI/nfsd.yml"] = "DockTransit",
                ["/Maps/_NF/POI/trademall.yml"] = "DockTransitTradeExpress",
            };
            foreach (var (path, dockTag) in outposts)
            {
                mapSystem.CreateMap(out var mapId);
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, $"Failed to load {path}");

                var schedules = 0;
                var transitDocks = 0;
                var busScheduleQuery = entMan.EntityQueryEnumerator<BusScheduleComponent, TransformComponent>();
                while (busScheduleQuery.MoveNext(out _, out _, out var xform))
                {
                    if (xform.GridUid == grid!.Value.Owner)
                        schedules++;
                }

                var dockQuery = entMan.EntityQueryEnumerator<PriorityDockComponent, TransformComponent>();
                while (dockQuery.MoveNext(out _, out var priority, out var xform))
                {
                    if (xform.GridUid == grid!.Value.Owner && priority.Matches(dockTag))
                        transitDocks++;
                }

                Assert.That(schedules, Is.GreaterThan(0), $"{path} must have a bus schedule");
                Assert.That(transitDocks, Is.GreaterThan(0), $"{path} must have a {dockTag} airlock");
                mapSystem.DeleteMap(mapId);
            }

            // The main station prototype is the bus depot.
            var stationProto = protoMan.Index<EntityPrototype>("StandardNanotrasenStation");
            Assert.That(stationProto.TryGetComponent<StationBusDepotComponent>(out _), Is.True,
                "StandardNanotrasenStation must have StationBusDepot");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TransitSetsUpRouteAndSpawnsBus()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSystem = server.System<SharedMapSystem>();
        var mapLoader = server.System<MapLoaderSystem>();
        var stationSystem = server.System<StationSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationBusDepotComponent>(station);
            stationSystem.AddGridToStation(station, map.Grid.Owner);

            mapSystem.CreateMap(out var outpostMap);
            Assert.That(mapLoader.TryLoadGrid(outpostMap, new ResPath("/Maps/_NF/POI/lodge.yml"), out var loaded), Is.True);
            var lodgeGrid = loaded!.Value.Owner;
            var transit = new StationTransitComponent();
            transit.Routes[new ProtoId<PublicTransitRoutePrototype>("SpawnPoints")] = 10;
            entMan.AddComponent(lodgeGrid, transit);
        });

        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            var shuttleCount = 0;
            var busQuery = entMan.EntityQueryEnumerator<TransitShuttleComponent>();
            while (busQuery.MoveNext(out var bus, out var transitShuttle))
            {
                shuttleCount++;
                var appearance = server.System<SharedAppearanceSystem>();
                var screens = entMan.GetComponent<TransformComponent>(bus).ChildEnumerator;
                var count = 0;
                while (screens.MoveNext(out var child))
                {
                    if (!entMan.HasComponent<ScreenComponent>(child))
                        continue;

                    count++;
                    Assert.That(appearance.TryGetData(child, TextScreenVisuals.TargetTime, out TimeSpan target), Is.True);
                    Assert.That(target, Is.EqualTo(transitShuttle.NextTransfer));
                }
                Assert.That(count, Is.Positive);
                Assert.That(transitShuttle.RouteId.Id, Is.EqualTo("SpawnPoints"));
            }

            Assert.That(shuttleCount, Is.GreaterThan(0), "Public transit must spawn at least one bus");
            Assert.That(entMan.GetComponent<StationTransitComponent>(map.Grid.Owner).Routes.ContainsKey(new ProtoId<PublicTransitRoutePrototype>("SpawnPoints")), Is.True,
                "The station grid must be registered as the bus depot stop");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TransitBusDepartsForNextStopAfterArrival()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = server.System<MapLoaderSystem>();
        var stationSystem = server.System<StationSystem>();
        var map = await pair.CreateTestMap();

        EntityUid depotGrid = default;
        EntityUid lodgeGrid = default;
        await server.WaitPost(() =>
        {
            // Keep FTL timings short; the initial bus launch still uses the 10 s per-route hyperspace.
            server.CfgMan.SetCVar(CCVars.FTLStartupTime, 0.1f);
            server.CfgMan.SetCVar(CCVars.FTLArrivalTime, 0.1f);
            server.CfgMan.SetCVar(CCVars.FTLTravelTime, 0.1f);

            var station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            entMan.EnsureComponent<StationBusDepotComponent>(station);
            stationSystem.AddGridToStation(station, map.Grid.Owner);
            depotGrid = map.Grid.Owner;

            Assert.That(mapLoader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/lodge.yml"),
                out var lodge, offset: new Vector2(500, 500)), Is.True);
            lodgeGrid = lodge!.Value.Owner;
            var transit = new StationTransitComponent();
            transit.Routes[new ProtoId<PublicTransitRoutePrototype>("SpawnPoints")] = 10;
            entMan.AddComponent(lodgeGrid, transit);
        });

        EntityUid bus = default;
        for (var i = 0; i < 600 && bus == default; i++)
        {
            await pair.RunTicksSync(1);
            await server.WaitAssertion(() =>
            {
                var buses = entMan.EntityQueryEnumerator<TransitShuttleComponent>();
                if (buses.MoveNext(out var uid, out _))
                    bus = uid;
            });
        }
        Assert.That(bus, Is.Not.EqualTo(EntityUid.Invalid), "Public transit must spawn a bus");

        TransitShuttleComponent transitBus = default!;
        await server.WaitAssertion(() =>
        {
            transitBus = entMan.GetComponent<TransitShuttleComponent>(bus);
            Assert.That(transitBus.CurrentGrid, Is.EqualTo(depotGrid), "The bus starts at the depot");
            Assert.That(entMan.HasComponent<FTLComponent>(bus), Is.True, "The bus starts with its initial FTL leg");
            Assert.That(entMan.GetComponent<FTLDriveComponent>(bus).Data.CooldownTime, Is.EqualTo(0f),
                "The bus must not keep the default FTL recharge delay");
            // Force the departure timer to expire while the bus is still in flight: a rejected leg
            // must not advance the route to the next stop.
            transitBus.NextTransfer = TimeSpan.Zero;
        });

        await pair.RunTicksSync(70);
        await server.WaitAssertion(() =>
        {
            Assert.That(transitBus.CurrentGrid, Is.EqualTo(depotGrid),
                "A rejected departure must not advance the bus route");
            Assert.That(transitBus.NextTransfer, Is.EqualTo(TimeSpan.Zero),
                "A rejected departure must not reschedule the bus");
        });

        // Initial hyperspace is 10 s; wait for the bus to arrive and its FTL component to clear.
        var arrived = false;
        for (var i = 0; i < 20 && !arrived; i++)
        {
            await pair.RunTicksSync(30);
            await server.WaitAssertion(() => arrived = !entMan.HasComponent<FTLComponent>(bus));
        }
        Assert.That(arrived, Is.True, "The bus FTL component must clear after arrival");

        var departed = false;
        for (var i = 0; i < 10 && !departed; i++)
        {
            await pair.RunTicksSync(30);
            await server.WaitAssertion(() =>
                departed = entMan.HasComponent<FTLComponent>(bus) && transitBus.CurrentGrid == lodgeGrid);
        }
        Assert.That(departed, Is.True, "The bus must depart for the next stop after arriving");
        await server.WaitAssertion(() =>
        {
            var target = entMan.GetComponent<FTLComponent>(bus).TargetCoordinates;
            var targetGrid = entMan.HasComponent<MapGridComponent>(target.EntityId)
                ? target.EntityId
                : entMan.GetComponent<TransformComponent>(target.EntityId).GridUid;
            Assert.That(targetGrid, Is.EqualTo(lodgeGrid), "The bus must FTL to the next stop, not back to the depot");
        });

        await pair.CleanReturnAsync();
    }
}
