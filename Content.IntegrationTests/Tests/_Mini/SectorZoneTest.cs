// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Tiles;
using Robust.Client.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorZoneTest
{
    [Test]
    public async Task ClassifiesPointsByShieldsAndProtectedGrids()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var containers = server.System<SharedContainerSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var zones = server.System<SectorZoneSystem>();

        EntityUid protectedGrid = default;
        EntityUid protectedMob = default;
        EntityUid containedMob = default;
        EntityUid stationMob = default;
        EntityUid farMob = default;
        Entity<MapGridComponent> shuttleGrid = default;
        Entity<MapGridComponent> longGrid = default;
        var stationCenter = Vector2.Zero;
        var stationRadius = 0f;
        var shuttleCenter = Vector2.Zero;
        var longGridOrigin = Vector2.Zero;

        await server.WaitAssertion(() =>
        {
            Assert.That(zones.GetZone(map.MapId, new Vector2(500f, 0f)), Is.Null,
                "a map without station or outpost shields has no zone");

            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            protectedGrid = maps.CreateGridEntity(map.MapId).Owner;
            transform.SetWorldPosition(protectedGrid, new Vector2(-2000f, 0f));
            var protectedComp = entMan.GetComponent<MapGridComponent>(protectedGrid);
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                    maps.SetTile(protectedGrid, protectedComp, new Vector2i(x, y), map.Tile.Tile);
            }
            entMan.EnsureComponent<ProtectedGridComponent>(protectedGrid);

            protectedMob = entMan.SpawnEntity("MobHuman",
                maps.GridTileToLocal(protectedGrid, protectedComp, Vector2i.Zero));

            var containerEnt = entMan.SpawnEntity(null,
                maps.GridTileToLocal(protectedGrid, protectedComp, new Vector2i(1, 1)));
            var container = containers.EnsureContainer<Container>(containerEnt, "zone-test");
            containedMob = entMan.SpawnEntity("MobHuman",
                maps.GridTileToLocal(protectedGrid, protectedComp, new Vector2i(1, 1)));
            Assert.That(containers.Insert(containedMob, container), Is.True);

            stationMob = entMan.SpawnEntity("MobHuman",
                maps.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero));

            shuttleGrid = maps.CreateGridEntity(map.MapId);
            transform.SetWorldPosition(shuttleGrid.Owner, new Vector2(2000f, 0f));
            maps.SetTile(shuttleGrid, Vector2i.Zero, map.Tile.Tile);
            var shuttleShield = entMan.AddComponent<SectorDeflectorComponent>(shuttleGrid.Owner);
            shuttleShield.ShuttleTier = 1;
            deflector.RefreshBounds(shuttleGrid.Owner, shuttleShield);
            shuttleCenter = Vector2.Transform(shuttleShield.Center, transform.GetWorldMatrix(shuttleGrid.Owner));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(zones.GetZone(protectedMob), Is.EqualTo(SectorZoneKind.Green),
                "an entity on a protected grid is green even without shields");
            Assert.That(zones.GetZone(protectedGrid), Is.EqualTo(SectorZoneKind.Green),
                "a protected grid entity itself is green");
            Assert.That(zones.GetZone(containedMob), Is.EqualTo(SectorZoneKind.Green),
                "a protected grid entity inside a container is green");
            Assert.That(zones.GetZone(map.MapId, shuttleCenter), Is.Null,
                "a shuttle shield is not a station anchor");

            var stationShield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, stationShield);
            stationCenter = Vector2.Transform(stationShield.Center, transform.GetWorldMatrix(map.Grid.Owner));
            stationRadius = stationShield.Radius;

            // A long grid whose origin is outside the green buffer but whose AABB centre is inside it.
            longGrid = maps.CreateGridEntity(map.MapId);
            longGridOrigin = stationCenter + new Vector2(450f, 0f);
            transform.SetWorldPosition(longGrid.Owner, longGridOrigin);
            var longTiles = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = -400; x <= 0; x++)
                longTiles.Add((new Vector2i(x, 0), map.Tile.Tile));
            maps.SetTiles(longGrid, longTiles);

            farMob = entMan.SpawnEntity("MobHuman",
                new EntityCoordinates(map.MapUid, stationCenter + new Vector2(1500f, 0f)));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var inside = stationCenter + new Vector2(stationRadius - 1f, 0f);
            var buffer = stationCenter + new Vector2(stationRadius + SectorZoneSystem.GreenBuffer - 50f, 0f);
            var gray = stationCenter + new Vector2(stationRadius + SectorZoneSystem.GreenBuffer + 50f, 0f);
            var red = stationCenter + new Vector2(SectorStationSideComponent.ShuttleDetectionRange + 1f, 0f);

            Assert.Multiple(() =>
            {
                Assert.That(zones.GetZone(map.MapId, inside), Is.EqualTo(SectorZoneKind.Green),
                    "inside a station shield is green");
                Assert.That(zones.GetZone(map.MapId, buffer), Is.EqualTo(SectorZoneKind.Green),
                    "within the 300 tile buffer outside the shield is green");
                Assert.That(zones.GetZone(map.MapId, gray), Is.EqualTo(SectorZoneKind.Gray),
                    "outside the buffer but within 1000 tiles of the shield centre is gray");
                Assert.That(zones.GetZone(map.MapId, red), Is.EqualTo(SectorZoneKind.Red),
                    "beyond 1000 tiles from the shield centre is red");
                Assert.That(zones.GetZone(map.MapId, shuttleCenter), Is.EqualTo(SectorZoneKind.Red),
                    "a shuttle shield is ignored even at its centre");
                Assert.That(zones.GetZone(stationMob), Is.EqualTo(SectorZoneKind.Green),
                    "an entity standing on the station grid is green");
                Assert.That(zones.GetZone(farMob), Is.EqualTo(SectorZoneKind.Red),
                    "an entity far from the shield is red");
                Assert.That(zones.GetZone(longGrid.Owner), Is.EqualTo(SectorZoneKind.Green),
                    "a grid entity uses its AABB centre, not its origin");
                Assert.That(zones.GetZone(map.MapId, longGridOrigin), Is.EqualTo(SectorZoneKind.Gray),
                    "the long grid origin itself lies outside the green buffer");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ZoneCaptionsFollowZoneTransitions()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var serverEnt = server.EntMan;
        var mapSystem = server.System<SharedMapSystem>();
        var transformSystem = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var sector = server.System<SectorExpeditionSystem>();
        var clientPlayer = client.ResolveDependency<IPlayerManager>();
        var captions = client.System<LocationCaptionSystem>();

        const string stationName = "Zone Test Station";
        var stationCenter = Vector2.Zero;
        var stationRadius = 0f;
        EntityUid mob = default;
        EntityCoordinates stationCoords = default;

        await server.WaitPost(() =>
        {
            // The pair comes from the pool; an earlier sector test may have left the layout flag set.
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, false);

            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    mapSystem.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var station = serverEnt.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSystem.RenameStation(station, stationName, loud: false);
            stationSystem.AddGridToStation(station, map.Grid.Owner, name: stationName);

            var shield = serverEnt.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, shield);
            stationCenter = Vector2.Transform(shield.Center, transformSystem.GetWorldMatrix(map.Grid.Owner));
            stationRadius = shield.Radius;

            stationCoords = mapSystem.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero);
            mob = serverEnt.SpawnEntity("MobHuman",
                new EntityCoordinates(map.MapUid, stationCenter + new Vector2(1500f, 0f)));
            server.PlayerMan.SetAttachedEntity(pair.Player!, mob, true);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(clientPlayer.LocalEntity, Is.Not.Null, "the local player must be attached on the client");
            Assert.That(captions.ActiveText, Is.Null, "the first spawn must not show a zone or location caption");
        });

        // Outside the regular sector round zones stay silent even when the point changes between red and gray.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(500f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null,
            "zone captions must stay off outside the sector round"));

        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(1500f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.Null));

        await server.WaitPost(() =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, true);
        });

        // Red -> Gray.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(500f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(Loc.GetString("sector-zone-caption-gray")),
                "moving from red to gray must show the gray zone caption"));

        // Gray -> Green.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(stationRadius + 100f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(Loc.GetString("sector-zone-caption-green")),
                "moving from gray into the green buffer must show the green zone caption"));

        // Entering the shield keeps the station name behavior.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, stationCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.ActiveText, Is.EqualTo(stationName),
            "entering a station shield must show the station name"));

        // Leaving the shield in one step, for example by FTL, announces the destination zone.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(1500f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(captions.ActiveText, Is.EqualTo(Loc.GetString("sector-zone-caption-red")),
                "jumping from a shield straight to red space must show the red zone caption"));

        // The pooled pair keeps system state while the dummy ticker is on, so clear the layout flag for the next test.
        await server.WaitPost(() =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, false);
        });

        await pair.CleanReturnAsync();
    }
}
