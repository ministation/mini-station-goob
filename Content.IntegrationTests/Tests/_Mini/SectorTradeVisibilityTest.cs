// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.Spawners.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Station.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Sector radar: each side must see its own trade post as a long-range marker (trade posts are
/// outside client PVS when viewed from the station) and must never see the other side's trade post.
/// </summary>
[TestFixture]
public sealed class SectorTradeVisibilityTest
{
    [Test]
    public async Task EachSideSeesOnlyItsOwnTradePostMarker()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var meta = server.System<MetaDataSystem>();
        var sector = server.System<SectorExpeditionSystem>();
        var stationSystem = server.System<StationSystem>();

        EntityUid typanMain = default;
        EntityUid typanTrade = default;
        EntityUid typanOutpost = default;
        EntityUid ntMain = default;
        EntityUid ntTrade = default;
        EntityUid ntOutpost = default;
        EntityUid ntShuttle = default;
        EntityUid typanStation = default;
        EntityUid ntStation = default;
        EntityUid typanConsole = default;
        EntityUid ntConsole = default;

        await server.WaitAssertion(() =>
        {
            var typanMainGrid = maps.CreateGridEntity(map.MapId);
            var typanTradeGrid = maps.CreateGridEntity(map.MapId);
            var typanOutpostGrid = maps.CreateGridEntity(map.MapId);
            var ntMainGrid = maps.CreateGridEntity(map.MapId);
            var ntTradeGrid = maps.CreateGridEntity(map.MapId);
            var ntOutpostGrid = maps.CreateGridEntity(map.MapId);
            var ntShuttleGrid = maps.CreateGridEntity(map.MapId);
            typanMain = typanMainGrid.Owner;
            typanTrade = typanTradeGrid.Owner;
            typanOutpost = typanOutpostGrid.Owner;
            ntMain = ntMainGrid.Owner;
            ntTrade = ntTradeGrid.Owner;
            ntOutpost = ntOutpostGrid.Owner;
            ntShuttle = ntShuttleGrid.Owner;

            // The main station grid is the largest member grid, as on real station maps.
            foreach (var grid in new[] { typanMainGrid, ntMainGrid })
            {
                for (var x = 0; x < 3; x++)
                {
                    for (var y = 0; y < 3; y++)
                        maps.SetTile(grid, new Vector2i(x, y), map.Tile.Tile);
                }

                entMan.EnsureComponent<ShuttleComponent>(grid.Owner);
            }

            foreach (var grid in new[] { typanTradeGrid, typanOutpostGrid, ntTradeGrid, ntOutpostGrid, ntShuttleGrid })
            {
                maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);
                entMan.EnsureComponent<ShuttleComponent>(grid.Owner);
            }

            entMan.EnsureComponent<TradeStationComponent>(typanTrade);
            entMan.EnsureComponent<TradeStationComponent>(ntTrade);
            entMan.EnsureComponent<LateJoinOutpostComponent>(typanOutpost).Name = "latejoin-outpost-trade-name";
            entMan.EnsureComponent<AdventurerOutpostComponent>(typanOutpost);
            entMan.EnsureComponent<LateJoinOutpostComponent>(ntOutpost).Name = "latejoin-outpost-trade-name";
            entMan.EnsureComponent<AdventurerOutpostComponent>(ntOutpost);

            xform.SetWorldPosition(typanMain, new Vector2(0f, 0f));
            xform.SetWorldPosition(typanTrade, new Vector2(0f, 80f));
            xform.SetWorldPosition(typanOutpost, new Vector2(0f, -80f));
            xform.SetWorldPosition(ntMain, new Vector2(4800f, 0f));
            xform.SetWorldPosition(ntTrade, new Vector2(4800f, 100f));
            xform.SetWorldPosition(ntOutpost, new Vector2(4800f, -100f));
            xform.SetWorldPosition(ntShuttle, new Vector2(500f, 0f));

            meta.SetEntityName(typanMain, "Тайпан");
            meta.SetEntityName(typanTrade, "Торговый аванпост Тайпана");
            meta.SetEntityName(typanOutpost, "Торговый центр Тайпана");
            meta.SetEntityName(ntMain, "Станция НТ");
            meta.SetEntityName(ntTrade, "Торговый аванпост");
            meta.SetEntityName(ntOutpost, "Торговый центр");
            meta.SetEntityName(ntShuttle, "Шаттл НТ");

            typanStation = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(typanStation);
            stationSystem.AddGridToStation(typanStation, typanMain);
            stationSystem.AddGridToStation(typanStation, typanTrade);
            stationSystem.AddGridToStation(typanStation, typanOutpost);

            ntStation = entMan.SpawnEntity(null, new MapCoordinates(new Vector2(4800f, 0f), map.MapId));
            entMan.EnsureComponent<StationDataComponent>(ntStation);
            stationSystem.AddGridToStation(ntStation, ntMain);
            stationSystem.AddGridToStation(ntStation, ntTrade);
            stationSystem.AddGridToStation(ntStation, ntOutpost);
            stationSystem.AddGridToStation(ntStation, ntShuttle);

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var tagStationSide = typeof(SectorExpeditionSystem).GetMethod("TagStationSide", flags)!;
            tagStationSide.Invoke(sector, new object[] { typanStation, entMan.GetComponent<StationDataComponent>(typanStation), TypanWarSide.Typan });
            tagStationSide.Invoke(sector, new object[] { ntStation, entMan.GetComponent<StationDataComponent>(ntStation), TypanWarSide.Nanotrasen });

            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, true);
            typeof(SectorExpeditionSystem).GetField("_ntGrid", flags)!.SetValue(sector, ntMain);
            typeof(SectorExpeditionSystem).GetField("_typanGrid", flags)!.SetValue(sector, typanMain);

            typanConsole = entMan.SpawnEntity("ComputerRadar", new EntityCoordinates(typanMain, Vector2.Zero));
            ntConsole = entMan.SpawnEntity("ComputerRadar", new EntityCoordinates(ntMain, Vector2.Zero));
        });

        var typanOwnHidden = true;
        var ntOwnHidden = true;
        var typanForeignHidden = false;
        var ntForeignHidden = false;
        var typanOutpostOwnHidden = true;
        var ntOutpostOwnHidden = true;
        var typanOutpostForeignHidden = false;
        var ntOutpostForeignHidden = false;
        var typanMarkers = new System.Collections.Generic.List<SectorNavMarker>();
        var ntMarkers = new System.Collections.Generic.List<SectorNavMarker>();
        NetEntity typanMainNet = default;
        NetEntity ntMainNet = default;
        NetEntity typanTradeNet = default;
        NetEntity ntTradeNet = default;
        NetEntity typanOutpostNet = default;
        NetEntity ntOutpostNet = default;
        NetEntity ntShuttleNet = default;

        await server.WaitAssertion(() =>
        {
            Assert.That(sector.TryGetObserverSide(typanConsole, out var typanSide), Is.True,
                "Typan radar console must resolve its side from the station grid");
            Assert.That(typanSide, Is.EqualTo(TypanWarSide.Typan));
            Assert.That(sector.TryGetObserverSide(ntConsole, out var ntSide), Is.True,
                "NT radar console must resolve its side from the station grid");
            Assert.That(ntSide, Is.EqualTo(TypanWarSide.Nanotrasen));

            typanOwnHidden = sector.IsHiddenFrom(typanTrade, TypanWarSide.Typan, typanConsole);
            typanForeignHidden = sector.IsHiddenFrom(ntTrade, TypanWarSide.Typan, typanConsole);
            ntOwnHidden = sector.IsHiddenFrom(ntTrade, TypanWarSide.Nanotrasen, ntConsole);
            ntForeignHidden = sector.IsHiddenFrom(typanTrade, TypanWarSide.Nanotrasen, ntConsole);
            typanOutpostOwnHidden = sector.IsHiddenFrom(typanOutpost, TypanWarSide.Typan, typanConsole);
            typanOutpostForeignHidden = sector.IsHiddenFrom(ntOutpost, TypanWarSide.Typan, typanConsole);
            ntOutpostOwnHidden = sector.IsHiddenFrom(ntOutpost, TypanWarSide.Nanotrasen, ntConsole);
            ntOutpostForeignHidden = sector.IsHiddenFrom(typanOutpost, TypanWarSide.Nanotrasen, ntConsole);

            typanMarkers = sector.GetNavMarkers(typanConsole, TypanWarSide.Typan);
            ntMarkers = sector.GetNavMarkers(ntConsole, TypanWarSide.Nanotrasen);
            typanMainNet = entMan.GetNetEntity(typanMain);
            ntMainNet = entMan.GetNetEntity(ntMain);
            typanTradeNet = entMan.GetNetEntity(typanTrade);
            ntTradeNet = entMan.GetNetEntity(ntTrade);
            typanOutpostNet = entMan.GetNetEntity(typanOutpost);
            ntOutpostNet = entMan.GetNetEntity(ntOutpost);
            ntShuttleNet = entMan.GetNetEntity(ntShuttle);
        });

        Assert.Multiple(() =>
        {
            Assert.That(typanOwnHidden, Is.False, "Typan must see its own trade post");
            Assert.That(ntOwnHidden, Is.False, "NT must see its own trade post");
            Assert.That(typanForeignHidden, Is.True, "Typan must not see the NT trade post");
            Assert.That(ntForeignHidden, Is.True, "NT must not see the Typan trade post");
            Assert.That(typanOutpostOwnHidden, Is.False, "Typan must see its own outpost");
            Assert.That(ntOutpostOwnHidden, Is.False, "NT must see its own outpost");
            Assert.That(typanOutpostForeignHidden, Is.True, "Typan must not see the NT outpost");
            Assert.That(ntOutpostForeignHidden, Is.True, "NT must not see the Typan outpost");

            Assert.That(typanMarkers.Any(m => m.Grid == typanTradeNet), Is.True,
                "Typan radar must carry a long-range marker for its own trade post, which is outside PVS");
            Assert.That(typanMarkers.Any(m => m.Grid == typanTradeNet && m.Kind == SectorNavMarkerKind.Station), Is.True,
                "Own trade post must be a long-range station marker, not a distance-limited shuttle marker");
            Assert.That(typanMarkers.Any(m => m.Grid == typanTradeNet && m.Name == "Торговый аванпост Тайпана"), Is.True,
                "Own trade post marker must keep the trade post name");
            Assert.That(typanMarkers.Any(m => m.Grid == ntTradeNet), Is.False,
                "Typan radar must never expose the NT trade post marker");

            Assert.That(ntMarkers.Any(m => m.Grid == ntTradeNet && m.Kind == SectorNavMarkerKind.Station), Is.True,
                "NT radar must carry a long-range marker for its own old trade post");
            Assert.That(ntMarkers.Any(m => m.Grid == typanTradeNet), Is.False,
                "NT radar must never expose the Typan trade post marker");
            Assert.That(typanMarkers.Any(m => m.Grid == typanOutpostNet && m.Kind == SectorNavMarkerKind.Station), Is.True,
                "Typan radar must carry a long-range marker for its own outpost");
            Assert.That(ntMarkers.Any(m => m.Grid == ntOutpostNet && m.Kind == SectorNavMarkerKind.Station), Is.True,
                "NT radar must carry a long-range marker for its own outpost");
            Assert.That(typanMarkers.Any(m => m.Grid == ntOutpostNet), Is.False,
                "Typan radar must never expose the NT outpost marker");
            Assert.That(ntMarkers.Any(m => m.Grid == typanOutpostNet), Is.False,
                "NT radar must never expose the Typan outpost marker");
            Assert.That(typanMarkers.Any(m => m.Grid == ntMainNet), Is.False,
                "a foreign home station must not be reported as a shuttle marker");
            Assert.That(typanMarkers.Any(m => m.Grid == ntShuttleNet && m.Kind == SectorNavMarkerKind.Shuttle), Is.True,
                "a real shuttle must stay visible as a shuttle marker within detection range");
        });

        // Side filtering must not degrade into a distance check: even a foreign post nearby stays hidden.
        var nearbyForeignHidden = false;
        var nearbyForeignMainHidden = false;
        var nearbyForeignOutpostHidden = false;
        var nearbyShuttleHidden = true;
        var nearbyForeignMarker = true;
        var nearbyForeignMainMarker = true;
        var nearbyForeignOutpostMarker = true;
        await server.WaitAssertion(() =>
        {
            xform.SetWorldPosition(ntTrade, new Vector2(0f, 120f));
            xform.SetWorldPosition(ntMain, new Vector2(-200f, 0f));
            xform.SetWorldPosition(ntOutpost, new Vector2(0f, -150f));
            nearbyForeignHidden = sector.IsHiddenFrom(ntTrade, TypanWarSide.Typan, typanConsole);
            nearbyForeignMainHidden = sector.IsHiddenFrom(ntMain, TypanWarSide.Typan, typanConsole);
            nearbyForeignOutpostHidden = sector.IsHiddenFrom(ntOutpost, TypanWarSide.Typan, typanConsole);
            nearbyShuttleHidden = sector.IsHiddenFrom(ntShuttle, TypanWarSide.Typan, typanConsole);
            var markers = sector.GetNavMarkers(typanConsole, TypanWarSide.Typan);
            nearbyForeignMarker = markers.Any(m => m.Grid == ntTradeNet);
            nearbyForeignMainMarker = markers.Any(m => m.Grid == ntMainNet);
            nearbyForeignOutpostMarker = markers.Any(m => m.Grid == ntOutpostNet);
        });

        Assert.Multiple(() =>
        {
            Assert.That(nearbyForeignHidden, Is.True,
                "A foreign trade post must stay hidden even within ShuttleDetectionRange");
            Assert.That(nearbyForeignMarker, Is.False,
                "A foreign trade post must not become a marker within ShuttleDetectionRange");
            Assert.That(nearbyForeignMainHidden, Is.True,
                "A foreign home station must stay hidden even within ShuttleDetectionRange");
            Assert.That(nearbyForeignOutpostHidden, Is.True,
                "A foreign outpost must stay hidden even within ShuttleDetectionRange");
            Assert.That(nearbyForeignMainMarker, Is.False,
                "A foreign home station must not become a marker within ShuttleDetectionRange");
            Assert.That(nearbyForeignOutpostMarker, Is.False,
                "A foreign outpost must not become a marker within ShuttleDetectionRange");
            Assert.That(nearbyShuttleHidden, Is.False,
                "A real foreign shuttle must stay visible within ShuttleDetectionRange");
        });

        // The pooled pair keeps system state while the dummy ticker is on, so clear the layout flag for the next test.
        await server.WaitPost(() =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, false);
        });

        await pair.CleanReturnAsync();
    }
}
