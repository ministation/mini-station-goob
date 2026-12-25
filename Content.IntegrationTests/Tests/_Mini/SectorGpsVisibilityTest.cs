// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared.GPS;
using Content.Goobstation.Shared.GPS.Components;
using Content.Server._Mini.TypanWar;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// GPS must follow sector visibility: foreign home stations and their beacons stay hidden,
/// both in merged-station rounds and during the war preset.
/// </summary>
[TestFixture]
public sealed class SectorGpsVisibilityTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task GpsHidesForeignStationBeacons(bool warMode)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var sector = server.System<SectorExpeditionSystem>();
        var stationSystem = server.System<StationSystem>();

        EntityUid gps = default;
        EntityUid ownBeacon = default;
        EntityUid foreignBeacon = default;

        await server.WaitAssertion(() =>
        {
            server.CfgMan.SetCVar(GoobCVars.GpsUpdateRate, 0.1f);

            var ntGridEntity = maps.CreateGridEntity(map.MapId);
            var ntGrid = ntGridEntity.Owner;
            var typanGrid = maps.CreateGridEntity(map.MapId);
            foreach (var grid in new[] { ntGridEntity, typanGrid })
                maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);

            xform.SetWorldPosition(ntGrid, Vector2.Zero);
            xform.SetWorldPosition(typanGrid.Owner, new Vector2(4800f, 0f));

            var ntStation = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(ntStation);
            stationSystem.AddGridToStation(ntStation, ntGrid);
            var typanStation = entMan.SpawnEntity(null, new MapCoordinates(new Vector2(4800f, 0f), map.MapId));
            entMan.EnsureComponent<StationDataComponent>(typanStation);
            stationSystem.AddGridToStation(typanStation, typanGrid.Owner);

            if (warMode)
            {
                var rule = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
                var war = entMan.EnsureComponent<TypanStationWarRuleComponent>(rule);
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                typeof(TypanStationWarRuleComponent).GetField(nameof(TypanStationWarRuleComponent.NtStation), fields)!.SetValue(war, ntStation);
                typeof(TypanStationWarRuleComponent).GetField(nameof(TypanStationWarRuleComponent.TypanStation), fields)!.SetValue(war, typanStation);
                typeof(SectorExpeditionSystem).GetField("_layoutApplied", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(sector, false);
            }
            else
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var tagStationSide = typeof(SectorExpeditionSystem).GetMethod("TagStationSide", flags)!;
                tagStationSide.Invoke(sector, new object[] { ntStation, entMan.GetComponent<StationDataComponent>(ntStation), TypanWarSide.Nanotrasen });
                tagStationSide.Invoke(sector, new object[] { typanStation, entMan.GetComponent<StationDataComponent>(typanStation), TypanWarSide.Typan });
                typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, true);
                typeof(SectorExpeditionSystem).GetField("_ntGrid", flags)!.SetValue(sector, ntGrid);
                typeof(SectorExpeditionSystem).GetField("_typanGrid", flags)!.SetValue(sector, typanGrid.Owner);
            }

            ownBeacon = entMan.SpawnEntity("DefaultStationBeacon", new EntityCoordinates(ntGrid, 0.5f, 0.5f));
            foreignBeacon = entMan.SpawnEntity("DefaultStationBeacon", new EntityCoordinates(typanGrid.Owner, 0.5f, 0.5f));

            gps = entMan.SpawnEntity("HandheldGPSBasic", new EntityCoordinates(ntGrid, 0.5f, 0.5f));
            var actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ntGrid, 0.5f, 0.5f));
            var ui = server.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(gps, GpsUiKey.Key, actor), Is.True, "GPS UI must open for the observer");
        });

        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(sector.IsGpsEntryHidden(ownBeacon, gps), Is.False, "own station beacon must stay visible");
            Assert.That(sector.IsGpsEntryHidden(foreignBeacon, gps), Is.True, "foreign station beacon must be hidden");
            var entries = entMan.GetComponent<GPSComponent>(gps).GpsEntries;
            Assert.That(entries.Any(e => e.NetEntity == entMan.GetNetEntity(ownBeacon)), Is.True,
                "GPS must show beacons of the observer's station");
            Assert.That(entries.Any(e => e.NetEntity == entMan.GetNetEntity(foreignBeacon)), Is.False,
                "GPS must hide beacons of a foreign station");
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
