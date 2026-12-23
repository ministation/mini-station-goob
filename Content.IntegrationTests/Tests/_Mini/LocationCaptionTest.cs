// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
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
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var locations = await SetupLocations(pair, map);
        await pair.RunTicksSync(10);

        var clientOutpost = pair.ToClientUid(locations.OutpostGrid.Owner);
        var clientShuttle = pair.ToClientUid(locations.ShuttleGrid.Owner);
        var captions = client.System<LocationCaptionSystem>();

        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(captions.TryResolveLocation(map.CGridUid, out _, out var stationName), Is.True,
                    "a station grid must resolve");
                Assert.That(stationName, Is.EqualTo(locations.StationName));

                Assert.That(captions.TryResolveLocation(clientOutpost, out var outpostLocation, out var outpostName), Is.True,
                    "an outpost grid must resolve");
                Assert.That(outpostLocation, Is.EqualTo(clientOutpost));
                Assert.That(outpostName, Is.EqualTo(locations.OutpostName),
                    "an outpost must use the localized name of its LateJoinOutpostComponent");

                Assert.That(captions.TryResolveLocation(clientShuttle, out _, out _), Is.False,
                    "a grid without a station membership must not produce a caption");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaptionFollowsLocationChanges()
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

        await server.WaitPost(() =>
        {
            mob = serverEnt.SpawnEntity("MobHuman",
                mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob, true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(clientPlayer.LocalEntity, Is.Not.Null, "the local player must be attached on the client");
            Assert.That(captions.ActiveText, Is.Null, "the first spawn must not show a location caption");
        });

        // Moving onto a shuttle must not show a caption.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob,
            mapSystem.GridTileToLocal(locations.ShuttleGrid.Owner, locations.ShuttleGrid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null));

        // Moving to the outpost shows its localized name.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob,
            mapSystem.GridTileToLocal(locations.OutpostGrid.Owner, locations.OutpostGrid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        TimeSpan outpostStart = default;
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.OutpostName));
            outpostStart = captions.ActiveStart;
        });

        // Returning to the station shows the station name again.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob,
            mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        TimeSpan firstStationStart = default;
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.StationName));
            Assert.That(captions.ActiveStart, Is.GreaterThan(outpostStart));
            firstStationStart = captions.ActiveStart;
        });

        // Leaving to a shuttle does not trigger a caption, and coming back triggers the station again.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob,
            mapSystem.GridTileToLocal(locations.ShuttleGrid.Owner, locations.ShuttleGrid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => transformSystem.SetCoordinates(mob,
            mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(locations.StationName));
            Assert.That(captions.ActiveStart, Is.GreaterThan(firstStationStart));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GhostCaptionFollowsLocationChanges()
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

        await server.WaitPost(() =>
        {
            ghost = serverEnt.SpawnEntity("MobObserver",
                mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero));
            server.PlayerMan.SetAttachedEntity(pair.Player!, ghost, true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.Null,
                "the first ghost location is the baseline and shows no caption");
        });

        await server.WaitPost(() => transformSystem.SetCoordinates(ghost,
            mapSystem.GridTileToLocal(locations.OutpostGrid.Owner, locations.OutpostGrid.Comp, Vector2i.Zero)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(locations.OutpostName),
                "warping as a ghost must show the new location caption"));

        await server.WaitPost(() => transformSystem.SetCoordinates(ghost,
            mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero)));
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

    private static async Task<TestLocations> SetupLocations(TestPair pair, TestMapData map)
    {
        var server = pair.Server;
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var stationJobs = server.System<StationJobsSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        const string stationName = "Test Station";
        EntityUid station = default;
        Entity<MapGridComponent> outpostGrid = default;
        Entity<MapGridComponent> shuttleGrid = default;
        var outpostName = string.Empty;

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

            shuttleGrid = mapSystem.CreateGridEntity(map.MapId);
            transformSystem.SetWorldPosition(shuttleGrid.Owner, new Vector2(-25f, 0f));
            mapSystem.SetTile(shuttleGrid.Owner, shuttleGrid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));

            outpostName = Loc.GetString("latejoin-outpost-trade-name");
        });

        return new TestLocations(station, outpostGrid, shuttleGrid, stationName, outpostName);
    }

    private sealed record TestLocations(
        EntityUid Station,
        Entity<MapGridComponent> OutpostGrid,
        Entity<MapGridComponent> ShuttleGrid,
        string StationName,
        string OutpostName);
}
