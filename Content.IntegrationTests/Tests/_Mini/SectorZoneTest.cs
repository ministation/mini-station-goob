// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.Locations;
using Content.Shared._Mini.TypanWar;
using Content.Shared.NPC.Systems;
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
    private const string PirateFaction = "NFPirate";

    private static void AssertZoneCaption(LocationCaptionSystem captions, SectorZoneKind zone)
    {
        Assert.Multiple(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(Loc.GetString(SectorZoneStyles.TitleLoc(zone))),
                $"zone caption title for {zone}");
            Assert.That(captions.ActiveDescription, Is.EqualTo(Loc.GetString(SectorZoneStyles.DescriptionLoc(zone))),
                $"zone caption description for {zone}");
            Assert.That(captions.ActiveColor, Is.EqualTo(SectorZoneStyles.GetColor(zone)),
                $"zone caption color for {zone}");
        });
    }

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
            longGridOrigin = stationCenter + new Vector2(350f, 0f);
            transform.SetWorldPosition(longGrid.Owner, longGridOrigin);
            var longTiles = new List<(Vector2i GridIndices, Tile Tile)>();
            for (var x = -650; x <= 0; x++)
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
                    "within the green buffer outside the shield is green");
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
    public async Task ClassifiesTradeCentersAsGreenZone()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var zones = server.System<SectorZoneSystem>();

        EntityUid tradeGrid = default;
        EntityUid mallGrid = default;
        EntityUid typanTradeGrid = default;
        EntityUid stationGrid = default;
        EntityUid tradeMob = default;
        EntityUid mallMob = default;
        EntityUid typanTradeMob = default;
        EntityUid observer = default;
        var tradeCenter = Vector2.Zero;
        var tradeRadius = 0f;
        var mallCenter = Vector2.Zero;
        var mallRadius = 0f;
        var typanCenter = Vector2.Zero;
        var stationCenter = Vector2.Zero;
        var stationRadius = 0f;

        await server.WaitPost(() =>
        {
            var tradeEntity = maps.CreateGridEntity(map.MapId);
            var mallEntity = maps.CreateGridEntity(map.MapId);
            var typanTradeEntity = maps.CreateGridEntity(map.MapId);
            var stationEntity = maps.CreateGridEntity(map.MapId);
            tradeGrid = tradeEntity.Owner;
            mallGrid = mallEntity.Owner;
            typanTradeGrid = typanTradeEntity.Owner;
            stationGrid = stationEntity.Owner;

            foreach (var grid in new[] { tradeEntity, mallEntity, typanTradeEntity, stationEntity })
            {
                for (var x = -1; x <= 1; x++)
                {
                    for (var y = -1; y <= 1; y++)
                        maps.SetTile(grid, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            xform.SetWorldPosition(tradeGrid, new Vector2(0f, 0f));
            xform.SetWorldPosition(mallGrid, new Vector2(0f, 4000f));
            xform.SetWorldPosition(typanTradeGrid, new Vector2(-4000f, 0f));
            xform.SetWorldPosition(stationGrid, new Vector2(0f, -250f));

            entMan.EnsureComponent<ProtectedGridComponent>(tradeGrid);
            entMan.EnsureComponent<TradeStationComponent>(tradeGrid);
            var tradeShield = entMan.AddComponent<SectorDeflectorComponent>(tradeGrid);
            tradeShield.Outpost = true;
            deflector.RefreshBounds(tradeGrid, tradeShield);
            tradeCenter = Vector2.Transform(tradeShield.Center, xform.GetWorldMatrix(tradeGrid));
            tradeRadius = tradeShield.Radius;

            entMan.EnsureComponent<ProtectedGridComponent>(mallGrid);
            entMan.EnsureComponent<AdventurerOutpostComponent>(mallGrid);
            var mallShield = entMan.AddComponent<SectorDeflectorComponent>(mallGrid);
            mallShield.Outpost = true;
            deflector.RefreshBounds(mallGrid, mallShield);
            mallCenter = Vector2.Transform(mallShield.Center, xform.GetWorldMatrix(mallGrid));
            mallRadius = mallShield.Radius;

            // The Taipan trade post is a trade anchor owned by Taipan, so it stays special.
            entMan.EnsureComponent<ProtectedGridComponent>(typanTradeGrid);
            entMan.EnsureComponent<TradeStationComponent>(typanTradeGrid);
            var typanSide = entMan.EnsureComponent<SectorStationSideComponent>(typanTradeGrid);
            typanSide.Side = TypanWarSide.Typan;
            typanSide.HideOnRadar = true;
            var typanShield = entMan.AddComponent<SectorDeflectorComponent>(typanTradeGrid);
            typanShield.Outpost = true;
            deflector.RefreshBounds(typanTradeGrid, typanShield);
            typanCenter = Vector2.Transform(typanShield.Center, xform.GetWorldMatrix(typanTradeGrid));

            var stationShield = entMan.AddComponent<SectorDeflectorComponent>(stationGrid);
            deflector.RefreshBounds(stationGrid, stationShield);
            stationCenter = Vector2.Transform(stationShield.Center, xform.GetWorldMatrix(stationGrid));
            stationRadius = stationShield.Radius;

            var tradeComp = entMan.GetComponent<MapGridComponent>(tradeGrid);
            tradeMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(tradeGrid, tradeComp, Vector2i.Zero));
            var mallComp = entMan.GetComponent<MapGridComponent>(mallGrid);
            mallMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(mallGrid, mallComp, Vector2i.Zero));
            var typanComp = entMan.GetComponent<MapGridComponent>(typanTradeGrid);
            typanTradeMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(typanTradeGrid, typanComp, Vector2i.Zero));
            observer = entMan.SpawnEntity("MobHuman", new MapCoordinates(new Vector2(0f, -3000f), map.MapId));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var tradeInside = tradeCenter + new Vector2(tradeRadius - 1f, 0f);
            var tradeBuffer = tradeCenter + new Vector2(tradeRadius + SectorZoneSystem.GreenBuffer - 50f, 0f);
            var tradeRange = tradeCenter + new Vector2(SectorStationSideComponent.ShuttleDetectionRange - 1f, 0f);
            var tradeRed = tradeCenter + new Vector2(SectorStationSideComponent.ShuttleDetectionRange + 100f, 0f);
            var mallRed = mallCenter + new Vector2(SectorStationSideComponent.ShuttleDetectionRange + 100f, 0f);
            var stationGreenOverlap = stationCenter + new Vector2(0f, stationRadius + SectorZoneSystem.GreenBuffer - 50f);

            Assert.Multiple(() =>
            {
                Assert.That(zones.GetZone(map.MapId, tradeCenter), Is.EqualTo(SectorZoneKind.Green),
                    "the trade station shield is green");
                Assert.That(zones.GetZone(map.MapId, tradeInside), Is.EqualTo(SectorZoneKind.Green),
                    "inside the trade station shield is green");
                Assert.That(zones.GetZone(map.MapId, tradeBuffer), Is.EqualTo(SectorZoneKind.Green),
                    "the trade station buffer is green");
                Assert.That(zones.GetZone(map.MapId, tradeRange), Is.EqualTo(SectorZoneKind.Gray),
                    "within 1000 m of the trade station outside its green buffer is gray");
                Assert.That(zones.GetZone(map.MapId, tradeRed), Is.EqualTo(SectorZoneKind.Red),
                    "beyond 1000 m from the trade station is red");
                Assert.That(zones.GetZone(tradeMob), Is.EqualTo(SectorZoneKind.Green),
                    "an entity on the trade station is green");
                Assert.That(zones.GetZone(tradeGrid), Is.EqualTo(SectorZoneKind.Green),
                    "the trade station grid itself is green");
                Assert.That(zones.GetZone(map.MapId, mallCenter), Is.EqualTo(SectorZoneKind.Green),
                    "the trade mall shield is green");
                Assert.That(zones.GetZone(mallMob), Is.EqualTo(SectorZoneKind.Green),
                    "an entity on the trade mall is green");
                Assert.That(zones.GetZone(mallGrid), Is.EqualTo(SectorZoneKind.Green),
                    "the trade mall grid itself is green");
                Assert.That(zones.GetZone(map.MapId, mallRed), Is.EqualTo(SectorZoneKind.Red),
                    "beyond 1000 m from the trade mall is red");
                Assert.That(zones.GetZone(map.MapId, stationGreenOverlap), Is.EqualTo(SectorZoneKind.Green),
                    "overlapping station and trade center buffers are green");
                Assert.That(zones.GetZone(map.MapId, typanCenter), Is.EqualTo(SectorZoneKind.Special),
                    "the Taipan trade post stays special");
                Assert.That(zones.GetZone(typanTradeGrid), Is.EqualTo(SectorZoneKind.Special),
                    "the Taipan trade post grid stays special");
                Assert.That(zones.GetZone(typanTradeMob), Is.EqualTo(SectorZoneKind.Special),
                    "an entity on the Taipan trade post stays special");
            });

            var circles = zones.GetZoneCircles(observer);
            Assert.Multiple(() =>
            {
                Assert.That(circles, Has.Count.EqualTo(4), "every anchor on the map has a circle");

                var tradeCircle = circles.Single(c => Vector2.Distance(c.Center, tradeCenter) < 1f);
                Assert.That(tradeCircle.Kind, Is.EqualTo(SectorZoneKind.Green), "the trade station circle is green");
                Assert.That(tradeCircle.Map, Is.EqualTo(map.MapId));
                Assert.That(tradeCircle.InnerRadius, Is.EqualTo(tradeRadius + SectorZoneSystem.GreenBuffer).Within(0.01f));
                Assert.That(tradeCircle.OuterRadius, Is.EqualTo(SectorStationSideComponent.ShuttleDetectionRange).Within(0.01f));

                var mallCircle = circles.Single(c => Vector2.Distance(c.Center, mallCenter) < 1f);
                Assert.That(mallCircle.Kind, Is.EqualTo(SectorZoneKind.Green), "the trade mall circle is green");
                Assert.That(mallCircle.InnerRadius, Is.EqualTo(mallRadius + SectorZoneSystem.GreenBuffer).Within(0.01f));

                var typanCircle = circles.Single(c => Vector2.Distance(c.Center, typanCenter) < 1f);
                Assert.That(typanCircle.Kind, Is.EqualTo(SectorZoneKind.Special), "the Taipan trade post circle stays special");
                Assert.That(typanCircle.OuterRadius, Is.EqualTo(typanCircle.InnerRadius).Within(0.01f),
                    "the Taipan trade post has no gray ring");

                var stationCircle = circles.Single(c => Vector2.Distance(c.Center, stationCenter) < 1f);
                Assert.That(stationCircle.Kind, Is.EqualTo(SectorZoneKind.Green), "a regular station circle stays green");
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
        var typanCenter = Vector2.Zero;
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

            // A Taipan shield provides the special zone for the red -> special transition.
            var typanGrid = mapSystem.CreateGridEntity(map.MapId);
            mapSystem.SetTile(typanGrid, Vector2i.Zero, map.Tile.Tile);
            transformSystem.SetWorldPosition(typanGrid.Owner, stationCenter + new Vector2(3000f, 0f));
            var typanShield = serverEnt.AddComponent<SectorDeflectorComponent>(typanGrid.Owner);
            typanShield.Typan = true;
            deflector.RefreshBounds(typanGrid.Owner, typanShield);
            typanCenter = Vector2.Transform(typanShield.Center, transformSystem.GetWorldMatrix(typanGrid.Owner));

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
            Assert.That(captions.ActiveDescription, Is.Null);
            Assert.That(captions.ActiveColor, Is.EqualTo(LocationCaptionEvent.DefaultColor));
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
        await client.WaitAssertion(() => AssertZoneCaption(captions, SectorZoneKind.Gray));

        // Gray -> Green.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(stationRadius + SectorZoneSystem.GreenBuffer * 0.5f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => AssertZoneCaption(captions, SectorZoneKind.Green));

        // Entering the shield keeps the station name behavior.
        await server.WaitPost(() => transformSystem.SetCoordinates(mob, stationCoords));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.ActiveText, Is.EqualTo(stationName),
                "entering a station shield must show the station name");
            Assert.That(captions.ActiveDescription, Is.Null, "location captions keep a single line");
            Assert.That(captions.ActiveColor, Is.EqualTo(LocationCaptionEvent.DefaultColor));
        });

        // Leaving the shield in one step, for example by FTL, announces the destination zone.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, stationCenter + new Vector2(1500f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => AssertZoneCaption(captions, SectorZoneKind.Red));

        // Red -> Special near the Taipan shield.
        await server.WaitPost(() => transformSystem.SetWorldPosition(mob, typanCenter));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => AssertZoneCaption(captions, SectorZoneKind.Special));

        // The pooled pair keeps system state while the dummy ticker is on, so clear the layout flag for the next test.
        await server.WaitPost(() =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, false);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClassifiesSpecialZonesAndHidesPirateOutpostFromNonPirates()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var zones = server.System<SectorZoneSystem>();
        var factions = server.System<NpcFactionSystem>();
        var mindSys = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();

        EntityUid typanGrid = default;
        EntityUid coveGrid = default;
        EntityUid pirateCoveMob = default;
        EntityUid nonPirateCoveMob = default;
        EntityUid pirateSpaceMob = default;
        EntityUid nonPirateMob = default;
        EntityUid pirateRoleMob = default;
        EntityUid pirateJobMob = default;
        EntityUid console = default;
        var ntCenter = Vector2.Zero;
        var typanCenter = Vector2.Zero;
        var coveCenter = Vector2.Zero;
        var coveRadius = 0f;
        var typanRadius = 0f;

        await server.WaitPost(() =>
        {
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            // Regular NT anchor at the map centre.
            var ntShield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, ntShield);
            ntCenter = Vector2.Transform(ntShield.Center, xform.GetWorldMatrix(map.Grid.Owner));

            // Taipan anchor opposite the pirate cove.
            var typanEntity = maps.CreateGridEntity(map.MapId);
            typanGrid = typanEntity.Owner;
            maps.SetTile(typanEntity, Vector2i.Zero, map.Tile.Tile);
            xform.SetWorldPosition(typanGrid, ntCenter + new Vector2(4800f, 0f));
            var typanShield = entMan.AddComponent<SectorDeflectorComponent>(typanGrid);
            typanShield.Typan = true;
            deflector.RefreshBounds(typanGrid, typanShield);
            typanCenter = Vector2.Transform(typanShield.Center, xform.GetWorldMatrix(typanGrid));
            typanRadius = typanShield.Radius;

            // Pirate cove: a protected outpost grid with a pirate shield.
            var coveEntity = maps.CreateGridEntity(map.MapId);
            coveGrid = coveEntity.Owner;
            maps.SetTile(coveEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(coveEntity, new Vector2i(1, 0), map.Tile.Tile);
            xform.SetWorldPosition(coveGrid, ntCenter - new Vector2(4800f, 0f));
            entMan.EnsureComponent<ProtectedGridComponent>(coveGrid);
            entMan.EnsureComponent<PirateOutpostComponent>(coveGrid);
            var coveShield = entMan.AddComponent<SectorDeflectorComponent>(coveGrid);
            coveShield.Outpost = true;
            coveShield.Pirate = true;
            deflector.RefreshBounds(coveGrid, coveShield);
            coveCenter = Vector2.Transform(coveShield.Center, xform.GetWorldMatrix(coveGrid));
            coveRadius = coveShield.Radius;

            // Observers: pirate by faction, mind role and job, plus non-pirates.
            pirateCoveMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(coveGrid, coveEntity.Comp, Vector2i.Zero));
            factions.AddFaction(pirateCoveMob, PirateFaction);
            nonPirateCoveMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(coveGrid, coveEntity.Comp, new Vector2i(1, 0)));
            nonPirateMob = entMan.SpawnEntity("MobHuman", maps.GridTileToLocal(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero));
            pirateSpaceMob = entMan.SpawnEntity("MobHuman", new MapCoordinates(coveCenter + new Vector2(0f, 60f), map.MapId));
            factions.AddFaction(pirateSpaceMob, PirateFaction);

            pirateRoleMob = entMan.SpawnEntity("MobHuman", new MapCoordinates(coveCenter + new Vector2(60f, 0f), map.MapId));
            var roleMind = mindSys.CreateMind(null);
            mindSys.TransferTo(roleMind.Owner, pirateRoleMob, mind: roleMind);
            roles.MindAddRole(roleMind.Owner, "MindRoleNFPirate");

            pirateJobMob = entMan.SpawnEntity("MobHuman", new MapCoordinates(coveCenter + new Vector2(-60f, 0f), map.MapId));
            var jobMind = mindSys.CreateMind(null);
            mindSys.TransferTo(jobMind.Owner, pirateJobMob, mind: jobMind);
            roles.MindAddJobRole(jobMind.Owner, jobPrototype: "NFPirate");

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(zones.GetZone(nonPirateMob), Is.EqualTo(SectorZoneKind.Green),
                    "the NT station shield keeps the regular green zone");
                Assert.That(zones.GetZone(map.MapId, typanCenter), Is.EqualTo(SectorZoneKind.Special),
                    "the Taipan shield creates the special zone");
                Assert.That(zones.GetZone(typanGrid), Is.EqualTo(SectorZoneKind.Special),
                    "the Taipan home grid is classified as special");

                Assert.That(zones.GetZone(map.MapId, coveCenter), Is.EqualTo(SectorZoneKind.Special),
                    "the geometric lookup includes the pirate anchor by default");
                Assert.That(zones.GetZone(map.MapId, coveCenter, includePirate: false), Is.EqualTo(SectorZoneKind.Red),
                    "without pirate anchors the cove falls back to red space");
                Assert.That(zones.GetZone(coveGrid), Is.EqualTo(SectorZoneKind.Special),
                    "the pirate protected outpost grid itself is special");
                Assert.That(zones.GetZone(pirateCoveMob), Is.EqualTo(SectorZoneKind.Special),
                    "a pirate on the cove is special");
                Assert.That(zones.GetZone(pirateSpaceMob), Is.EqualTo(SectorZoneKind.Special),
                    "a pirate near the cove shield is special");
                Assert.That(zones.GetZone(pirateRoleMob), Is.EqualTo(SectorZoneKind.Special),
                    "a mob with the pirate mind role is special near the cove");
                Assert.That(zones.GetZone(pirateJobMob), Is.EqualTo(SectorZoneKind.Special),
                    "a mob with a pirate job is special near the cove");
                Assert.That(zones.GetZone(nonPirateCoveMob), Is.EqualTo(SectorZoneKind.Red),
                    "a non-pirate on the pirate cove must not see a green or special zone");
                Assert.That(zones.GetZone(map.MapId, typanCenter + new Vector2(SectorStationSideComponent.ShuttleDetectionRange - 100f, 0f)),
                    Is.EqualTo(SectorZoneKind.Red),
                    "Taipan has no gray ring: the space inside the old detection range stays red");
                Assert.That(zones.GetZone(map.MapId, typanCenter + new Vector2(typanRadius + SectorZoneSystem.GreenBuffer + 50f, 0f)),
                    Is.EqualTo(SectorZoneKind.Red),
                    "just outside the Taipan special buffer is red, not gray");
                Assert.That(zones.GetZone(map.MapId, coveCenter + new Vector2(0f, coveRadius + SectorZoneSystem.GreenBuffer + 50f)),
                    Is.EqualTo(SectorZoneKind.Red),
                    "just outside the pirate cove special buffer is red, not gray");
            });

            var nonPirateCircles = zones.GetZoneCircles(nonPirateMob);
            Assert.Multiple(() =>
            {
                Assert.That(nonPirateCircles, Has.Count.EqualTo(2),
                    "a non-pirate sees only the NT and Taipan zone circles");
                Assert.That(nonPirateCircles.Any(c => c.Kind == SectorZoneKind.Green &&
                    Vector2.Distance(c.Center, ntCenter) < 1f), Is.True, "the NT circle is green");
                Assert.That(nonPirateCircles.Any(c => c.Kind == SectorZoneKind.Special &&
                    Vector2.Distance(c.Center, typanCenter) < 1f), Is.True, "the Taipan circle is special");
                Assert.That(nonPirateCircles.Any(c => Vector2.Distance(c.Center, coveCenter) < 1f), Is.False,
                    "the pirate cove circle must be hidden from non-pirates");
            });

            var pirateCircles = zones.GetZoneCircles(pirateCoveMob);
            Assert.That(pirateCircles, Has.Count.EqualTo(3), "a pirate sees the pirate cove circle too");
            var coveCircle = pirateCircles.Single(c => Vector2.Distance(c.Center, coveCenter) < 1f);
            Assert.Multiple(() =>
            {
                Assert.That(coveCircle.Kind, Is.EqualTo(SectorZoneKind.Special));
                Assert.That(coveCircle.Map, Is.EqualTo(map.MapId));
                Assert.That(coveCircle.InnerRadius, Is.EqualTo(coveRadius + SectorZoneSystem.GreenBuffer).Within(0.01f));
                Assert.That(coveCircle.OuterRadius, Is.EqualTo(coveCircle.InnerRadius).Within(0.01f),
                    "the pirate cove has no gray ring");

                var typanCircle = pirateCircles.Single(c => Vector2.Distance(c.Center, typanCenter) < 1f);
                Assert.That(typanCircle.Kind, Is.EqualTo(SectorZoneKind.Special));
                Assert.That(typanCircle.OuterRadius, Is.EqualTo(typanCircle.InnerRadius).Within(0.01f),
                    "Taipan has no gray ring");
            });

            Assert.That(zones.GetZoneCircles(console), Has.Count.EqualTo(2),
                "a console without a pirate pilot must not see the pirate cove circle");
            Assert.That(zones.GetZoneCircles(console, actor: pirateCoveMob), Has.Count.EqualTo(3),
                "an actor pirate reveals the pirate cove circle on the console map");
        });

        await pair.CleanReturnAsync();
    }
}
