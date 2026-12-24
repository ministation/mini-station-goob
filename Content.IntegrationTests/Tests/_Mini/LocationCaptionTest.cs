// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ServerLocationCaptionSystem = Content.Server._Mini.Locations.LocationCaptionSystem;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class LocationCaptionTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    [Test]
    public async Task ResolvesStationOutpostAndNonStationGrids()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var locations = await SetupLocations(pair, map);
        await pair.RunTicksSync(10);

        var captions = server.System<ServerLocationCaptionSystem>();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(captions.TryResolveLocation(map.Grid.Owner, out _, out var stationName), Is.True,
                    "a station grid must resolve");
                Assert.That(stationName, Is.EqualTo(locations.StationName));

                Assert.That(captions.TryResolveLocation(locations.OutpostGrid.Owner, out var outpostLocation, out var outpostName), Is.True,
                    "an outpost grid must resolve");
                Assert.That(outpostLocation, Is.EqualTo(locations.OutpostGrid.Owner));
                Assert.That(outpostName, Is.EqualTo(locations.OutpostName),
                    "an outpost must use the localized name of its LateJoinOutpostComponent");

                Assert.That(captions.TryResolveLocation(locations.ShuttleGrid.Owner, out _, out _), Is.False,
                    "a grid without a station membership must not produce a caption");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaptionFollowsShieldBoundaryNotGridChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var locations = await SetupLocations(pair, map);
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var clientPlayer = client.ResolveDependency<IPlayerManager>();
        var captions = client.System<LocationCaptionSystem>();
        EntityUid mob = default;
        EntityCoordinates stationCoords = default;
        EntityCoordinates outpostCoords = default;
        EntityCoordinates shuttleCoords = default;

        await server.WaitPost(() =>
        {
            stationCoords = mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero);
            outpostCoords = mapSystem.GridTileToLocal(locations.OutpostGrid.Owner, locations.OutpostGrid.Comp, Vector2i.Zero);
            shuttleCoords = mapSystem.GridTileToLocal(locations.ShuttleGrid.Owner, locations.ShuttleGrid.Comp, Vector2i.Zero);
            mob = serverEnt.SpawnEntity("MobHuman", stationCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob, true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(clientPlayer.LocalEntity, Is.Not.Null, "the local player must be attached on the client");
            Assert.That(captions.ActiveText, Is.Null, "the first spawn must not show a location caption");
        });

        // Docked shuttles are inside the station shield: changing grids must not repeat the station caption.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, shuttleCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null,
            "stepping onto a docked shuttle grid must not show the station caption"));

        await server.WaitPost(() => transformSystem.SetCoordinates(mob, stationCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null,
            "stepping back from a docked shuttle must not show the station caption"));

        // Leaving the station shield into open space shows nothing.
        await server.WaitPost(() =>
        {
            var openSpace = new EntityCoordinates(map.MapUid,
                locations.StationCenter + new Vector2(0f, locations.StationRadius + 10f));
            transformSystem.SetCoordinates(mob, openSpace);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null,
            "leaving a shield must not show a caption"));

        // Crossing the station shield boundary inward shows the station name.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, stationCoords));
        await pair.RunTicksSync(10);
        TimeSpan stationStart = default;
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.StationName));
            stationStart = captions.ActiveStart;
        });

        // Crossing into the outpost shield shows the outpost name.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, outpostCoords));
        await pair.RunTicksSync(10);
        TimeSpan outpostStart = default;
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.OutpostName));
            Assert.That(captions.ActiveStart, Is.GreaterThan(stationStart));
            outpostStart = captions.ActiveStart;
        });

        // Returning through the station shield shows the station name again.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, stationCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.StationName));
            Assert.That(captions.ActiveStart, Is.GreaterThan(outpostStart));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GridChangesWithoutShieldsDoNotShowCaption()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var locations = await SetupLocations(pair, map, withShields: false);
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var captions = client.System<LocationCaptionSystem>();
        EntityUid mob = default;
        EntityCoordinates stationCoords = default;
        EntityCoordinates outpostCoords = default;
        EntityCoordinates shuttleCoords = default;

        await server.WaitPost(() =>
        {
            stationCoords = mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero);
            outpostCoords = mapSystem.GridTileToLocal(locations.OutpostGrid.Owner, locations.OutpostGrid.Comp, Vector2i.Zero);
            shuttleCoords = mapSystem.GridTileToLocal(locations.ShuttleGrid.Owner, locations.ShuttleGrid.Comp, Vector2i.Zero);
            mob = serverEnt.SpawnEntity("MobHuman", stationCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob, true);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null));

        // Without deflector shields, moving between grids must not trigger captions.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, outpostCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null));

        await server.WaitPost(() => transformSystem.SetCoordinates(mob, shuttleCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null));

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GhostCaptionFollowsShieldChanges()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var locations = await SetupLocations(pair, map);
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var captions = client.System<LocationCaptionSystem>();
        EntityUid ghost = default;
        EntityCoordinates stationCoords = default;
        EntityCoordinates outpostCoords = default;

        await server.WaitPost(() =>
        {
            stationCoords = mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero);
            outpostCoords = mapSystem.GridTileToLocal(locations.OutpostGrid.Owner, locations.OutpostGrid.Comp, Vector2i.Zero);
            ghost = serverEnt.SpawnEntity("MobObserver", stationCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost, true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.Null,
                "the first ghost location is the baseline and shows no caption");
        });

        await server.WaitPost(() => transformSystem.SetCoordinates(ghost, outpostCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(locations.OutpostName),
                "warping as a ghost into an outpost shield must show the outpost caption"));

        await server.WaitPost(() => transformSystem.SetCoordinates(ghost, stationCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(locations.StationName)));

        await pair.CleanReturnAsync();
    }

    [Test]
    public void LongLocationCaptionSplitsIntoTwoLines()
    {
        static float Measure(string text) => text.Length * 10f;

        Assert.That(LocationCaptionOverlay.TrySplitIntoTwoLines("Short name", Measure, 500f,
            out var shortFirst, out var shortSecond, out _), Is.False);
        Assert.Multiple(() =>
        {
            Assert.That(shortFirst, Is.EqualTo("Short name"));
            Assert.That(shortSecond, Is.Empty);
        });

        const string name = "Очень длинное название станции";
        Assert.That(LocationCaptionOverlay.TrySplitIntoTwoLines(name, Measure, 200f,
            out var first, out var second, out var secondStart), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first, Is.Not.Empty);
            Assert.That(second, Is.Not.Empty);
            Assert.That(first + " " + second, Is.EqualTo(name), "splitting must keep every word");
            Assert.That(secondStart, Is.EqualTo(name.Length - second.Length));
            Assert.That(Math.Max(Measure(first), Measure(second)), Is.LessThan(Measure(name)),
                "both lines must be narrower than the original caption");
        });

        Assert.That(LocationCaptionOverlay.TrySplitIntoTwoLines("Супердлинноесловобезпробелов", Measure, 50f,
            out _, out _, out _), Is.False, "a word without whitespace falls back to scaling down");
    }

    private static async Task<TestLocations> SetupLocations(TestPair pair, TestMapData map, bool withShields = true)
    {
        var server = pair.Server;
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var stationJobs = server.System<StationJobsSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        const string stationName = "Test Station";
        EntityUid station = default;
        Entity<MapGridComponent> outpostGrid = default;
        Entity<MapGridComponent> shuttleGrid = default;
        var outpostName = string.Empty;
        var stationCenter = Vector2.Zero;
        var stationRadius = 0f;

        await server.WaitPost(() =>
        {
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    mapSystem.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = serverEnt.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSystem.RenameStation(station, stationName, loud: false);
            stationSystem.AddGridToStation(station, map.Grid.Owner, name: stationName);
            stationJobs.TrySetJobSlot(station, Passenger, 5, true);

            outpostGrid = mapSystem.CreateGridEntity(map.MapId);
            transformSystem.SetWorldPosition(outpostGrid.Owner, new Vector2(25f, 0f));
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    mapSystem.SetTile(outpostGrid.Owner, outpostGrid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            stationSystem.AddGridToStation(station, outpostGrid.Owner);
            var outpost = serverEnt.AddComponent<LateJoinOutpostComponent>(outpostGrid.Owner);
            outpost.Name = "latejoin-outpost-trade-name";
            outpost.Jobs = new List<ProtoId<JobPrototype>> { Passenger };

            if (withShields)
            {
                var stationShield = serverEnt.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
                deflector.RefreshBounds(map.Grid.Owner, stationShield);
                stationCenter = Vector2.Transform(stationShield.Center, transformSystem.GetWorldMatrix(map.Grid.Owner));
                stationRadius = stationShield.Radius;

                var outpostShield = serverEnt.AddComponent<SectorDeflectorComponent>(outpostGrid.Owner);
                outpostShield.Outpost = true;
                deflector.RefreshBounds(outpostGrid.Owner, outpostShield);
            }

            // A docked shuttle sits inside the station shield; without shields it is placed far away.
            shuttleGrid = mapSystem.CreateGridEntity(map.MapId);
            mapSystem.SetTile(shuttleGrid.Owner, shuttleGrid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
            var shuttlePosition = withShields
                ? new Vector2(stationCenter.X + stationRadius * 0.6f, stationCenter.Y)
                : new Vector2(-25f, 0f);
            transformSystem.SetWorldPosition(shuttleGrid.Owner, shuttlePosition);

            outpostName = Loc.GetString("latejoin-outpost-trade-name");
        });

        return new TestLocations(station, outpostGrid, shuttleGrid, stationName, outpostName,
            stationCenter, stationRadius);
    }

    private sealed record TestLocations(
        EntityUid Station,
        Entity<MapGridComponent> OutpostGrid,
        Entity<MapGridComponent> ShuttleGrid,
        string StationName,
        string OutpostName,
        Vector2 StationCenter,
        float StationRadius);
}
