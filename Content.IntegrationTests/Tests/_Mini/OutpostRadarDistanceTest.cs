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
    public async Task TradeAndExpeditionOutpostsSpawnAtConfiguredDistanceAndVisibleOnRadar()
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
                Assert.That(distance, Is.GreaterThanOrEqualTo(199.5f),
                    $"{name} must not spawn closer than 200 tiles to the station");
                Assert.That(distance, Is.LessThanOrEqualTo(800.5f),
                    $"{name} must not spawn further than 800 tiles from the station");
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
                Assert.That(distance, Is.GreaterThanOrEqualTo(199.5f),
                    $"{name} must not spawn closer than 200 tiles to the station");
                Assert.That(distance, Is.LessThanOrEqualTo(800.5f),
                    $"{name} must not spawn further than 800 tiles from the station");
                Assert.That((outpost.Flags & IFFFlags.Hide) == 0, $"{name} must not have IFF hide enabled");
                Assert.That(outpost.CanDraw, Is.True, $"{name} must be drawn on other grids' radars");
                Assert.That(outpost.OtherLabel, Is.Not.Null.And.Not.Empty, $"{name} must expose an IFF label to other grids");
                Assert.That(outpost.SelfLabel, Is.Not.Null.And.Not.Empty, $"{name} must also have its own grid label");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OutpostsKeepMinimumDistanceFromStationAndEachOther()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        var stationCenter = Vector2.Zero;
        var stationBox = new Box2();
        var outpostBoxes = new List<Box2>();

        await server.WaitPost(() =>
        {
            var cfg = server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.EmergencyShuttleEnabled, false);
            cfg.SetCVar(CCVars.GridFill, true);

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

            var spawn = entMan.GetComponent<GridSpawnComponent>(station);
#pragma warning disable RA0002
            foreach (var key in spawn.Groups.Keys.Where(k => k is not ("trade" or "adventurer_trade" or "expedition_lodge" or "security_outpost")).ToList())
                spawn.Groups.Remove(key);
#pragma warning restore RA0002

            stationSys.AddGridToStation(station, map.Grid.Owner);
            var ev = new StationPostInitEvent((station, data));
            entMan.EventBus.RaiseLocalEvent(station, ref ev, true);

            stationBox = xformSys.GetWorldMatrix(map.Grid.Owner).TransformBox(map.Grid.Comp.LocalAABB);
            stationCenter = stationBox.Center;

            foreach (var grid in mapSys.GetAllGrids(map.MapId))
            {
                if (grid.Owner == map.Grid.Owner)
                    continue;

                outpostBoxes.Add(xformSys.GetWorldMatrix(grid).TransformBox(grid.Comp.LocalAABB));
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(outpostBoxes, Has.Count.EqualTo(4), "all four station outposts must spawn");

            foreach (var box in outpostBoxes)
            {
                var centerDistance = Vector2.Distance(stationCenter, box.Center);
                Assert.That(centerDistance, Is.GreaterThanOrEqualTo(199.5f),
                    "outpost must not spawn closer than 200 tiles to the station");
                Assert.That(centerDistance, Is.LessThanOrEqualTo(800.5f),
                    "outpost must not spawn further than 800 tiles from the station");
                Assert.That(BoxGap(box, stationBox), Is.GreaterThanOrEqualTo(199.5f),
                    "outpost must keep at least 200 tiles of clear space from the station");
            }

            for (var i = 0; i < outpostBoxes.Count; i++)
            {
                for (var j = i + 1; j < outpostBoxes.Count; j++)
                {
                    var centerDistance = Vector2.Distance(outpostBoxes[i].Center, outpostBoxes[j].Center);
                    Assert.That(centerDistance, Is.GreaterThanOrEqualTo(199.5f),
                        "outposts must not spawn closer than 200 tiles to each other");
                    Assert.That(BoxGap(outpostBoxes[i], outpostBoxes[j]), Is.GreaterThanOrEqualTo(199.5f),
                        "outposts must keep at least 200 tiles of clear space from each other");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    private static float BoxGap(Box2 a, Box2 b)
    {
        var dx = MathF.Max(0f, MathF.Max(a.Left - b.Right, b.Left - a.Right));
        var dy = MathF.Max(0f, MathF.Max(a.Bottom - b.Top, b.Bottom - a.Top));
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
