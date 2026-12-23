// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.CCVar;
using Content.Shared.Station.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class OutpostRadarDistanceTest
{
    [Test]
    public async Task TradeAndExpeditionOutpostsSpawnNearAndVisibleOnRadar()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var shuttles = server.System<ShuttleSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        var stationCenter = Vector2.Zero;
        var outposts = new Dictionary<string, (Vector2 Center, IFFFlags Flags, bool CanDraw, string? OtherLabel, string? SelfLabel)>();
        var tradeName = string.Empty;
        var lodgeName = string.Empty;

        await server.WaitPost(() =>
        {
            // Avoid loading the huge CentComm map while spawning a station in this focused test.
            // GridFill is disabled by default in integration tests, but GridSpawns needs it enabled.
            var cfg = server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.EmergencyShuttleEnabled, false);
            cfg.SetCVar(CCVars.GridFill, true);

            tradeName = Loc.GetString("latejoin-outpost-trade-name");
            lodgeName = Loc.GetString("latejoin-outpost-lodge-name");

            // A station-sized grid so the outposts land within the station radar range.
            for (var x = -20; x <= 20; x++)
            {
                for (var y = -20; y <= 20; y++)
                    mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            var station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var data = entMan.GetComponent<StationDataComponent>(station);
            entMan.RemoveComponent<StationCargoShuttleComponent>(station);
            entMan.RemoveComponent<StationEmergencyShuttleComponent>(station);
            entMan.RemoveComponent<StationArrivalsComponent>(station);
            entMan.RemoveComponent<StationCentcommComponent>(station);

            // Only the two outpost groups; avoid loading cargo, security, ruins and wrecks in this test.
            var spawn = entMan.GetComponent<GridSpawnComponent>(station);
#pragma warning disable RA0002
            foreach (var key in spawn.Groups.Keys.Where(k => k is not ("adventurer_trade" or "expedition_lodge")).ToList())
                spawn.Groups.Remove(key);
#pragma warning restore RA0002

            stationSys.AddGridToStation(station, map.Grid.Owner);
            var ev = new StationPostInitEvent((station, data));
            entMan.EventBus.RaiseLocalEvent(station, ref ev, true);

            var stationBox = xformSys.GetWorldMatrix(map.Grid.Owner).TransformBox(map.Grid.Comp.LocalAABB);
            stationCenter = stationBox.Center;

            var query = entMan.EntityQueryEnumerator<LateJoinOutpostComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (!entMan.HasComponent<MapGridComponent>(uid))
                    continue;

                var name = entMan.GetComponent<MetaDataComponent>(uid).EntityName;
                var grid = entMan.GetComponent<MapGridComponent>(uid);
                var center = xformSys.GetWorldMatrix(uid).TransformBox(grid.LocalAABB).Center;
                entMan.TryGetComponent<IFFComponent>(uid, out var iff);
                var physics = entMan.GetComponent<PhysicsComponent>(uid);
                outposts[name] = (center, iff?.Flags ?? IFFFlags.None, shuttles.CanDraw(uid, physics, iff),
                    shuttles.GetIFFLabel(uid, component: iff), shuttles.GetIFFLabel(uid, self: true, component: iff));
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(outposts.Keys, Is.EquivalentTo(new[] { tradeName, lodgeName }),
                "both the trade and expedition outposts must spawn");

            foreach (var name in new[] { tradeName, lodgeName })
            {
                var outpost = outposts[name];
                var distance = Vector2.Distance(stationCenter, outpost.Center);
                // The spawn offset is measured from the station AABB expanded by the outpost size,
                // so the grid center can land close to the radar range even at 160 tiles offset.
                Assert.That(distance, Is.LessThan(SharedRadarConsoleSystem.DefaultMaxRange),
                    $"{name} must spawn within the station radar radius");
                Assert.That((outpost.Flags & IFFFlags.Hide) == 0, $"{name} must not have IFF hide enabled");
                Assert.That(outpost.CanDraw, Is.True, $"{name} must be drawn on other grids' radars");
                Assert.That(outpost.OtherLabel, Is.Not.Null.And.Not.Empty, $"{name} must expose an IFF label to other grids");
                Assert.That(outpost.SelfLabel, Is.Not.Null.And.Not.Empty, $"{name} must also have its own grid label");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SecurityOutpostSpawnsFarFromStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var shuttles = server.System<ShuttleSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        var stationCenter = Vector2.Zero;
        var outposts = new Dictionary<string, (Vector2 Center, IFFFlags Flags, bool CanDraw, string? OtherLabel, string? SelfLabel)>();
        var securityName = string.Empty;

        await server.WaitPost(() =>
        {
            // Avoid loading the huge CentComm map while spawning a station in this focused test.
            // GridFill is disabled by default in integration tests, but GridSpawns needs it enabled.
            var cfg = server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.EmergencyShuttleEnabled, false);
            cfg.SetCVar(CCVars.GridFill, true);

            securityName = Loc.GetString("latejoin-outpost-security-name");

            // Same station-sized grid as the trade and lodge test so distances are comparable.
            for (var x = -20; x <= 20; x++)
            {
                for (var y = -20; y <= 20; y++)
                    mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            var station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var data = entMan.GetComponent<StationDataComponent>(station);
            entMan.RemoveComponent<StationCargoShuttleComponent>(station);
            entMan.RemoveComponent<StationEmergencyShuttleComponent>(station);
            entMan.RemoveComponent<StationArrivalsComponent>(station);
            entMan.RemoveComponent<StationCentcommComponent>(station);

            // Only the security outpost group; avoid loading trade, cargo, ruins and wrecks in this test.
            var spawn = entMan.GetComponent<GridSpawnComponent>(station);
#pragma warning disable RA0002
            foreach (var key in spawn.Groups.Keys.Where(k => k != "security_outpost").ToList())
                spawn.Groups.Remove(key);
#pragma warning restore RA0002

            stationSys.AddGridToStation(station, map.Grid.Owner);
            var ev = new StationPostInitEvent((station, data));
            entMan.EventBus.RaiseLocalEvent(station, ref ev, true);

            var stationBox = xformSys.GetWorldMatrix(map.Grid.Owner).TransformBox(map.Grid.Comp.LocalAABB);
            stationCenter = stationBox.Center;

            var query = entMan.EntityQueryEnumerator<LateJoinOutpostComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (!entMan.HasComponent<MapGridComponent>(uid))
                    continue;

                var name = entMan.GetComponent<MetaDataComponent>(uid).EntityName;
                var grid = entMan.GetComponent<MapGridComponent>(uid);
                var center = xformSys.GetWorldMatrix(uid).TransformBox(grid.LocalAABB).Center;
                entMan.TryGetComponent<IFFComponent>(uid, out var iff);
                var physics = entMan.GetComponent<PhysicsComponent>(uid);
                outposts[name] = (center, iff?.Flags ?? IFFFlags.None, shuttles.CanDraw(uid, physics, iff),
                    shuttles.GetIFFLabel(uid, component: iff), shuttles.GetIFFLabel(uid, self: true, component: iff));
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(outposts.Keys, Is.EquivalentTo(new[] { securityName }),
                "the security outpost must spawn once");

            foreach (var name in new[] { securityName })
            {
                var outpost = outposts[name];
                var distance = Vector2.Distance(stationCenter, outpost.Center);
                Assert.That(distance, Is.GreaterThan(180f),
                    $"{name} must spawn far from the station");
                Assert.That(distance, Is.LessThan(1000f),
                    $"{name} must stay within reach of the station");
                Assert.That((outpost.Flags & IFFFlags.Hide) == 0, $"{name} must not have IFF hide enabled");
                Assert.That(outpost.CanDraw, Is.True, $"{name} must be drawn on other grids' radars");
                Assert.That(outpost.OtherLabel, Is.Not.Null.And.Not.Empty, $"{name} must expose an IFF label to other grids");
                Assert.That(outpost.SelfLabel, Is.Not.Null.And.Not.Empty, $"{name} must also have its own grid label");
            }
        });

        await pair.CleanReturnAsync();
    }
}
