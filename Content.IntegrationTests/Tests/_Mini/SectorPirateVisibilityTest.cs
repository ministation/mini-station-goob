// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.CCVar;
using Content.Shared.NPC.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Sector round wiring for pirates and Taipan shuttles: the NT station is centred at the origin,
/// Taipan and the pirate cove spawn at random outer positions with debris around them,
/// the pirate cove is only visible to pirates, and Taipan shuttle crews see their own trade post.
/// </summary>
[TestFixture]
public sealed class SectorPirateVisibilityTest
{
    private const string PirateFaction = "NFPirate";

    private static void SetLayout(SectorExpeditionSystem sector, EntityUid ntGrid, EntityUid typanGrid)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, true);
        typeof(SectorExpeditionSystem).GetField("_ntGrid", flags)!.SetValue(sector, ntGrid);
        typeof(SectorExpeditionSystem).GetField("_typanGrid", flags)!.SetValue(sector, typanGrid);
    }

    private static void ResetLayout(SectorExpeditionSystem sector)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(SectorExpeditionSystem).GetField("_layoutApplied", flags)!.SetValue(sector, false);
        typeof(SectorExpeditionSystem).GetField("_ntGrid", flags)!.SetValue(sector, null);
        typeof(SectorExpeditionSystem).GetField("_typanGrid", flags)!.SetValue(sector, null);
    }

    private static Vector2 GridCenter(IEntityManager entMan, SharedTransformSystem xform, EntityUid grid)
    {
        var comp = entMan.GetComponent<MapGridComponent>(grid);
        return xform.GetWorldMatrix(grid).TransformBox(comp.LocalAABB).Center;
    }

    [Test]
    public async Task RoundLayoutCentersStationAndRandomizesOuterStations()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var sector = server.System<SectorExpeditionSystem>();

        EntityUid ntGrid = default;
        EntityUid typanGrid = default;
        EntityUid coveGrid = default;
        EntityUid typanExtraGrid = default;

        await server.WaitPost(() =>
        {
            var cfg = server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.GridFill, true);

            // Non-zero starting station position, like maps saved away from the origin.
            var ntEntity = maps.CreateGridEntity(map.MapId);
            ntGrid = ntEntity.Owner;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    maps.SetTile(ntEntity, new Vector2i(x, y), map.Tile.Tile);
            }
            xform.SetWorldPosition(ntGrid, new Vector2(-64f, -64f));

            // The Taipan station starts on its own map, like the real round before the merge.
            maps.CreateMap(out var typanMapId);
            var typanEntity = maps.CreateGridEntity(typanMapId);
            typanGrid = typanEntity.Owner;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    maps.SetTile(typanEntity, new Vector2i(x, y), map.Tile.Tile);
            }

            // A pre-placed grid on the Typan map must survive the merge even though it is not a station member.
            var extraEntity = maps.CreateGridEntity(typanMapId);
            typanExtraGrid = extraEntity.Owner;
            maps.SetTile(extraEntity, Vector2i.Zero, map.Tile.Tile);
            xform.SetWorldPosition(typanExtraGrid, new Vector2(100f, 50f));

            // The pirate cove is spawned by the NT station and starts close to it.
            var coveEntity = maps.CreateGridEntity(map.MapId);
            coveGrid = coveEntity.Owner;
            maps.SetTile(coveEntity, Vector2i.Zero, map.Tile.Tile);
            xform.SetWorldPosition(coveGrid, GridCenter(entMan, xform, ntGrid) + new Vector2(250f, 300f));
            entMan.EnsureComponent<PirateOutpostComponent>(coveGrid);

            var ntStation = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            var typanStation = entMan.SpawnEntity("StandardTypanStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(ntStation, ntGrid);
            stationSystem.AddGridToStation(ntStation, coveGrid);
            stationSystem.AddGridToStation(typanStation, typanGrid);

            // Keep the layout test cheap: one tiny debris chunk per outer station instead of the full wrecks group.
            var spawn = entMan.GetComponent<GridSpawnComponent>(ntStation);
#pragma warning disable RA0002
            spawn.Groups["wrecks"] = new DungeonSpawnGroup
            {
                MinCount = 1,
                MaxCount = 1,
                MinimumDistance = 100f,
                MaximumDistance = 200f,
                Protos = { "ChunkDebrisSmall" },
            };
#pragma warning restore RA0002
        });

        var applied = false;
        await server.WaitPost(() =>
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var apply = typeof(SectorExpeditionSystem).GetMethod("TryApplyRoundLayout", flags)!;
            applied = (bool) apply.Invoke(sector, null)!;
        });

        // Dungeon debris is generated asynchronously; wait until both outer stations have debris.
        // A single debris chunk may be split into several grids when its noise islands are disconnected.
        var debris = new List<EntityUid>();
        var excluded = new HashSet<EntityUid> { map.Grid.Owner, ntGrid, typanGrid, coveGrid, typanExtraGrid };
        var outerDebrisFound = false;
        for (var i = 0; i < 400 && !outerDebrisFound; i++)
        {
            await server.WaitRunTicks(5);
            await server.WaitPost(() =>
            {
                debris.Clear();
                var gridQuery = entMan.EntityQueryEnumerator<MapGridComponent, TransformComponent>();
                while (gridQuery.MoveNext(out var uid, out _, out var gridXform))
                {
                    if (gridXform.MapID == map.MapId && !excluded.Contains(uid))
                        debris.Add(uid);
                }

                var typanCenter = GridCenter(entMan, xform, typanGrid);
                var coveCenter = GridCenter(entMan, xform, coveGrid);
                var nearTaipan = false;
                var nearCove = false;
                foreach (var debrisUid in debris)
                {
                    var center = GridCenter(entMan, xform, debrisUid);
                    nearTaipan |= Vector2.Distance(center, typanCenter) < 1000f;
                    nearCove |= Vector2.Distance(center, coveCenter) < 1000f;
                }

                outerDebrisFound = nearTaipan && nearCove;
            });
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(applied, Is.True, "the sector round layout must apply to the two stations");

            var ntPos = GridCenter(entMan, xform, ntGrid);
            var typanPos = GridCenter(entMan, xform, typanGrid);
            var covePos = GridCenter(entMan, xform, coveGrid);
            var typanDistance = Vector2.Distance(typanPos, Vector2.Zero);
            var coveDistance = Vector2.Distance(covePos, Vector2.Zero);

            Assert.Multiple(() =>
            {
                Assert.That(xform.GetMapId(typanGrid), Is.EqualTo(map.MapId),
                    "the Taipan station grid must be merged onto the NT station map");
                Assert.That(xform.GetMapId(typanExtraGrid), Is.EqualTo(map.MapId),
                    "non-station grids on the Typan map must be merged onto the NT station map");
                Assert.That(Vector2.Distance(GridCenter(entMan, xform, typanExtraGrid), typanPos), Is.LessThan(200f),
                    "the pre-placed Typan grid must stay next to the moved Taipan station");
                Assert.That(Vector2.Distance(ntPos, Vector2.Zero), Is.LessThan(0.5f),
                    "the NT station must always be centred at (0, 0)");
                Assert.That(typanDistance, Is.InRange(SectorExpeditionSystem.SectorOuterRadiusMin - 0.5f,
                    SectorExpeditionSystem.SectorOuterRadiusMax + 0.5f),
                    "the Taipan station must spawn at a random outer distance");
                Assert.That(coveDistance, Is.InRange(SectorExpeditionSystem.SectorOuterRadiusMin - 0.5f,
                    SectorExpeditionSystem.SectorOuterRadiusMax + 0.5f),
                    "the pirate cove must spawn at a random outer distance");
                Assert.That(Vector2.Distance(typanPos, covePos), Is.GreaterThan(SectorExpeditionSystem.SectorOuterRadiusMin),
                    "the pirate cove must stay far away from Taipan");
            });

            Assert.That(debris, Is.Not.Empty, "Taipan and the pirate cove must each get debris");
            var anchorPositions = new[] { ntPos, typanPos, covePos };
            var counts = new int[anchorPositions.Length];
            foreach (var uid in debris)
            {
                var center = GridCenter(entMan, xform, uid);
                var nearest = 0;
                for (var i = 1; i < anchorPositions.Length; i++)
                {
                    if (Vector2.Distance(center, anchorPositions[i]) < Vector2.Distance(center, anchorPositions[nearest]))
                        nearest = i;
                }
                counts[nearest]++;
                Assert.That(Vector2.Distance(center, anchorPositions[nearest]), Is.LessThan(1000f),
                    "debris must stay near the station it was spawned around");
            }
            Assert.Multiple(() =>
            {
                Assert.That(counts[0], Is.Zero, "outer debris must not spawn around the NT station");
                Assert.That(counts[1], Is.GreaterThan(0), "Taipan must get debris");
                Assert.That(counts[2], Is.GreaterThan(0), "the pirate cove must get debris");
            });

            var coveSide = entMan.GetComponent<SectorStationSideComponent>(coveGrid);
            Assert.Multiple(() =>
            {
                Assert.That(coveSide.PirateOnly, Is.True, "the pirate outpost grid must be pirate-only");
                Assert.That(coveSide.HideOnRadar, Is.True, "the pirate outpost grid must stay hidden on the map");
                Assert.That(coveSide.Side, Is.EqualTo(TypanWarSide.Nanotrasen), "the cove stays owned by the NT station");
                Assert.That(entMan.GetComponent<SectorDeflectorComponent>(typanGrid).Typan, Is.True,
                    "the Taipan home shield must be marked as Taipan");
            });
        });

        await server.WaitPost(() => ResetLayout(sector));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PirateOutpostIsHiddenFromNonPiratesAndMarkedOnlyForPirates()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var meta = server.System<MetaDataSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var sector = server.System<SectorExpeditionSystem>();
        var factions = server.System<NpcFactionSystem>();
        var mindSys = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var consoleSystem = server.System<ShuttleConsoleSystem>();

        EntityUid ntGrid = default;
        EntityUid typanGrid = default;
        EntityUid coveGrid = default;
        EntityUid shuttleGrid = default;
        EntityUid nonPirateMob = default;
        EntityUid pirateMob = default;
        EntityUid pirateRoleMob = default;
        EntityUid pirateJobMob = default;
        EntityUid ntConsole = default;
        EntityUid pirateConsole = default;
        EntityUid coveConsole = default;
        NetEntity coveNet = default;
        var ntCenter = Vector2.Zero;
        var coveCenter = Vector2.Zero;

        await server.WaitPost(() =>
        {
            var ntEntity = maps.CreateGridEntity(map.MapId);
            var typanEntity = maps.CreateGridEntity(map.MapId);
            var coveEntity = maps.CreateGridEntity(map.MapId);
            var shuttleEntity = maps.CreateGridEntity(map.MapId);
            ntGrid = ntEntity.Owner;
            typanGrid = typanEntity.Owner;
            coveGrid = coveEntity.Owner;
            shuttleGrid = shuttleEntity.Owner;
            maps.SetTile(ntEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(typanEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(coveEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(shuttleEntity, Vector2i.Zero, map.Tile.Tile);

            xform.SetWorldPosition(ntGrid, new Vector2(0f, 0f));
            xform.SetWorldPosition(typanGrid, new Vector2(4800f, 0f));
            xform.SetWorldPosition(coveGrid, new Vector2(-4800f, 0f));
            xform.SetWorldPosition(shuttleGrid, new Vector2(2400f, -500f));
            ntCenter = GridCenter(entMan, xform, ntGrid);
            coveCenter = GridCenter(entMan, xform, coveGrid);

            // Shields so the shuttle nav state also carries observer-specific zone circles.
            var ntShield = entMan.AddComponent<SectorDeflectorComponent>(ntGrid);
            deflector.RefreshBounds(ntGrid, ntShield);
            var typanShield = entMan.AddComponent<SectorDeflectorComponent>(typanGrid);
            typanShield.Typan = true;
            deflector.RefreshBounds(typanGrid, typanShield);
            var coveShield = entMan.AddComponent<SectorDeflectorComponent>(coveGrid);
            coveShield.Outpost = true;
            coveShield.Pirate = true;
            deflector.RefreshBounds(coveGrid, coveShield);

            entMan.EnsureComponent<PirateOutpostComponent>(coveGrid);
            meta.SetEntityName(coveGrid, "Пиратская бухта");

            var ntSide = entMan.EnsureComponent<SectorStationSideComponent>(ntGrid);
            ntSide.Side = TypanWarSide.Nanotrasen;
            ntSide.HideOnRadar = true;
            var typanSide = entMan.EnsureComponent<SectorStationSideComponent>(typanGrid);
            typanSide.Side = TypanWarSide.Typan;
            typanSide.HideOnRadar = true;
            var coveSide = entMan.EnsureComponent<SectorStationSideComponent>(coveGrid);
            coveSide.Side = TypanWarSide.Nanotrasen;
            coveSide.HideOnRadar = true;
            coveSide.PirateOnly = true;

            nonPirateMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ntGrid, new Vector2(0.5f, 0.5f)));
            pirateMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ntGrid, new Vector2(0.5f, 0.5f)));
            factions.AddFaction(pirateMob, PirateFaction);

            pirateRoleMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ntGrid, new Vector2(0.5f, 0.5f)));
            var roleMind = mindSys.CreateMind(null);
            mindSys.TransferTo(roleMind.Owner, pirateRoleMob, mind: roleMind);
            roles.MindAddRole(roleMind.Owner, "MindRoleNFPirate");

            pirateJobMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ntGrid, new Vector2(0.5f, 0.5f)));
            var jobMind = mindSys.CreateMind(null);
            mindSys.TransferTo(jobMind.Owner, pirateJobMob, mind: jobMind);
            roles.MindAddJobRole(jobMind.Owner, jobPrototype: "NFPirate");

            ntConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(ntGrid, new Vector2(0.5f, 0.5f)));
            pirateConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            entMan.GetComponent<ShuttleConsoleComponent>(pirateConsole).SubscribedPilots.Add(pirateMob);
            coveConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(coveGrid, new Vector2(0.5f, 0.5f)));

            coveNet = entMan.GetNetEntity(coveGrid);
            SetLayout(sector, ntGrid, typanGrid);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, nonPirateMob), Is.True,
                    "an NT observer must not see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Typan, nonPirateMob), Is.True,
                    "a Typan observer must not see the pirate cove either");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, ntConsole), Is.True,
                    "a console without a pirate pilot must not see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, pirateMob), Is.False,
                    "a pirate faction mob must see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, pirateRoleMob), Is.False,
                    "a mob with the pirate mind role must see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, pirateJobMob), Is.False,
                    "a mob with a pirate job must see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, pirateConsole), Is.False,
                    "a console with a pirate pilot must see the pirate cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, coveConsole), Is.False,
                    "a console on the pirate outpost must see the cove");
                Assert.That(sector.IsHiddenFrom(coveGrid, TypanWarSide.Nanotrasen, ntConsole, actor: pirateMob), Is.False,
                    "the acting pirate pilot must reveal the pirate cove");
            });

            var nonPirateMarkers = sector.GetNavMarkers(nonPirateMob, TypanWarSide.Nanotrasen);
            var pirateMarkers = sector.GetNavMarkers(pirateMob, null);
            var roleMarkers = sector.GetNavMarkers(pirateRoleMob, null);
            var consoleMarkers = sector.GetNavMarkers(pirateConsole, null);
            Assert.Multiple(() =>
            {
                Assert.That(nonPirateMarkers.Any(m => m.Grid == coveNet), Is.False,
                    "non-pirate radar must never expose the pirate cove marker");
                Assert.That(pirateMarkers.Any(m => m.Grid == coveNet &&
                    m.Kind == SectorNavMarkerKind.Station && m.Name == "Пиратская бухта"), Is.True,
                    "pirate radar must expose the pirate cove as a long-range station marker");
                Assert.That(roleMarkers.Any(m => m.Grid == coveNet), Is.True,
                    "a pirate mind role must expose the pirate cove marker");
                Assert.That(consoleMarkers.Any(m => m.Grid == coveNet), Is.True,
                    "a console with a pirate pilot must expose the pirate cove marker");
            });

            // Shuttle console state feeds the client radar: circles and the pirate flag are observer-specific.
            var pirateNav = consoleSystem.GetNavState(
                new Entity<RadarConsoleComponent?, TransformComponent?>(pirateConsole, null, null), new());
            var nonPirateNav = consoleSystem.GetNavState(
                new Entity<RadarConsoleComponent?, TransformComponent?>(ntConsole, null, null), new());

            Assert.Multiple(() =>
            {
                Assert.That(pirateNav.SectorRadarActive, Is.True, "the sector radar must be active");
                Assert.That(pirateNav.ObserverIsPirate, Is.True,
                    "a pirate-piloted console must be marked as a pirate observer");
                Assert.That(pirateNav.SectorMarkers.Any(m => m.Grid == coveNet), Is.True,
                    "the pirate nav state must contain the pirate cove marker");
                Assert.That(pirateNav.SectorZoneCircles, Has.Count.EqualTo(3),
                    "a pirate sees the NT, Taipan and pirate cove zone circles");

                Assert.That(nonPirateNav.ObserverIsPirate, Is.False, "a regular console is not a pirate observer");
                Assert.That(nonPirateNav.SectorMarkers.Any(m => m.Grid == coveNet), Is.False,
                    "the non-pirate nav state must not contain the pirate cove marker");
                Assert.That(nonPirateNav.SectorZoneCircles, Has.Count.EqualTo(2),
                    "a non-pirate sees only the NT and Taipan zone circles");
                Assert.That(nonPirateNav.SectorZoneCircles.Any(c => Vector2.Distance(c.Center, coveCenter) < 1f),
                    Is.False, "the pirate cove circle must be absent for non-pirates");
                Assert.That(nonPirateNav.SectorZoneCircles.Any(c => Vector2.Distance(c.Center, ntCenter) < 1f),
                    Is.True, "the NT station circle must be present for non-pirates");
            });
        });

        await server.WaitPost(() => ResetLayout(sector));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TypanShuttleConsoleResolvesTypanAndSeesOwnTradePost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var meta = server.System<MetaDataSystem>();
        var sector = server.System<SectorExpeditionSystem>();
        var mindSys = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();

        EntityUid ntGrid = default;
        EntityUid typanGrid = default;
        EntityUid typanTradeGrid = default;
        EntityUid shuttleGrid = default;
        EntityUid jobConsole = default;
        EntityUid factionConsole = default;
        EntityUid ntConsole = default;
        EntityUid emptyConsole = default;
        NetEntity typanTradeNet = default;

        await server.WaitPost(() =>
        {
            var ntEntity = maps.CreateGridEntity(map.MapId);
            var typanEntity = maps.CreateGridEntity(map.MapId);
            var tradeEntity = maps.CreateGridEntity(map.MapId);
            var shuttleEntity = maps.CreateGridEntity(map.MapId);
            ntGrid = ntEntity.Owner;
            typanGrid = typanEntity.Owner;
            typanTradeGrid = tradeEntity.Owner;
            shuttleGrid = shuttleEntity.Owner;
            maps.SetTile(ntEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(typanEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(tradeEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(shuttleEntity, Vector2i.Zero, map.Tile.Tile);

            xform.SetWorldPosition(ntGrid, new Vector2(0f, 0f));
            xform.SetWorldPosition(typanGrid, new Vector2(4800f, 0f));
            xform.SetWorldPosition(typanTradeGrid, new Vector2(4800f, 100f));
            xform.SetWorldPosition(shuttleGrid, new Vector2(2400f, -500f));

            entMan.EnsureComponent<TradeStationComponent>(typanTradeGrid);
            meta.SetEntityName(typanTradeGrid, "Торговый аванпост Тайпана");

            var ntSide = entMan.EnsureComponent<SectorStationSideComponent>(ntGrid);
            ntSide.Side = TypanWarSide.Nanotrasen;
            ntSide.HideOnRadar = true;
            var typanSide = entMan.EnsureComponent<SectorStationSideComponent>(typanGrid);
            typanSide.Side = TypanWarSide.Typan;
            typanSide.HideOnRadar = true;
            var tradeSide = entMan.EnsureComponent<SectorStationSideComponent>(typanTradeGrid);
            tradeSide.Side = TypanWarSide.Typan;
            tradeSide.HideOnRadar = true;

            // The shuttle grid is not part of any station: only its pilot's job or faction identifies the side.
            jobConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            factionConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            ntConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            emptyConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));

            var typanJobPilot = entMan.SpawnEntity("MobHuman", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            var jobMind = mindSys.CreateMind(null);
            mindSys.TransferTo(jobMind.Owner, typanJobPilot, mind: jobMind);
            roles.MindAddJobRole(jobMind.Owner, jobPrototype: "TypanPatrol");
            entMan.GetComponent<ShuttleConsoleComponent>(jobConsole).SubscribedPilots.Add(typanJobPilot);

            var typanFactionPilot = entMan.SpawnEntity("MobHuman", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            entMan.EnsureComponent<TypanWarFactionComponent>(typanFactionPilot).Side = TypanWarSide.Typan;
            entMan.GetComponent<ShuttleConsoleComponent>(factionConsole).SubscribedPilots.Add(typanFactionPilot);

            var ntPilot = entMan.SpawnEntity("MobHuman", new EntityCoordinates(shuttleGrid, new Vector2(0.5f, 0.5f)));
            var ntMind = mindSys.CreateMind(null);
            mindSys.TransferTo(ntMind.Owner, ntPilot, mind: ntMind);
            roles.MindAddJobRole(ntMind.Owner, jobPrototype: "Passenger");
            entMan.GetComponent<ShuttleConsoleComponent>(ntConsole).SubscribedPilots.Add(ntPilot);

            typanTradeNet = entMan.GetNetEntity(typanTradeGrid);
            SetLayout(sector, ntGrid, typanGrid);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(sector.TryGetObserverSide(jobConsole, out var jobSide), Is.True,
                    "a shuttle console piloted by a Taipan job holder must resolve its side");
                Assert.That(jobSide, Is.EqualTo(TypanWarSide.Typan));

                Assert.That(sector.TryGetObserverSide(factionConsole, out var factionSide), Is.True,
                    "a shuttle console piloted by a Typan faction holder must resolve its side");
                Assert.That(factionSide, Is.EqualTo(TypanWarSide.Typan));

                Assert.That(sector.TryGetObserverSide(ntConsole, out var ntSide), Is.True);
                Assert.That(ntSide, Is.EqualTo(TypanWarSide.Nanotrasen));

                Assert.That(sector.TryGetObserverSide(emptyConsole, out _), Is.False,
                    "a shuttle console outside StationData without pilots must not resolve a side");
            });

            Assert.That(entMan.HasComponent<StationMemberComponent>(shuttleGrid), Is.False,
                "the shuttle grid must not belong to any station data");

            Assert.That(sector.TryGetObserverSide(jobConsole, out var typanSide), Is.True);
            var typanMarkers = sector.GetNavMarkers(jobConsole, typanSide);
            Assert.That(typanMarkers.Any(m => m.Grid == typanTradeNet && m.Kind == SectorNavMarkerKind.Station),
                Is.True, "a Taipan shuttle must see the Taipan trade post as a long-range marker");

            Assert.That(sector.TryGetObserverSide(ntConsole, out var ntObserverSide), Is.True);
            var ntMarkers = sector.GetNavMarkers(ntConsole, ntObserverSide);
            Assert.That(ntMarkers.Any(m => m.Grid == typanTradeNet), Is.False,
                "an NT shuttle must not see the Taipan trade post");
        });

        await server.WaitPost(() => ResetLayout(sector));
        await pair.CleanReturnAsync();
    }
}
