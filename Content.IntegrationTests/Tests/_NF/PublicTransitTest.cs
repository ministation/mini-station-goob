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
using Content.Shared._NF.PublicTransit.Components;
using Content.Shared._NF.PublicTransit.Prototypes;
using Content.Shared._NF.Shipyard.Prototypes;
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
}
