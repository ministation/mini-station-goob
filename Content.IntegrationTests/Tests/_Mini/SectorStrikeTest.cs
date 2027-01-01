// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Reflection;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
using Content.Server.Cuffs;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Server._Mini.TypanWar;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.NPC.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorStrikeTest
{
    private const string PirateFaction = "NFPirate";

    [Test]
    public async Task ClassifiesHostileShuttlesAndRejectsSecurityOrConfiscated()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var strike = server.System<SectorStrikeSystem>();
        await SetSectorActive(pair, false);

        var (pirateGrid, pirateConsole) = await CreateShuttle(pair, map, new Vector2(0f, 1000f), hostile: true);
        var piratePilot = await SpawnCrew(pair, pirateGrid, faction: PirateFaction);
        await SubscribePilot(pair, pirateConsole, piratePilot);

        var (markerGrid, markerConsole) = await CreateShuttle(pair, map, new Vector2(100f, 1000f),
            consoleProto: "ComputerTabletopShuttleAntag");
        var markerPilot = await SpawnCrew(pair, markerGrid, faction: PirateFaction);
        await SubscribePilot(pair, markerConsole, markerPilot);

        var (typanGrid, typanConsole) = await CreateShuttle(pair, map, new Vector2(200f, 1000f),
            hostile: true, typan: true);
        var typanPilot = await SpawnCrew(pair, typanGrid, typan: true);
        await SubscribePilot(pair, typanConsole, typanPilot);

        var (securityGrid, securityConsole) = await CreateShuttle(pair, map, new Vector2(300f, 1000f));
        var securityOfficer = await SpawnCrew(pair, securityGrid, job: "SecurityOfficer");
        var piratePrisoner = await SpawnCrew(pair, securityGrid, faction: PirateFaction);
        await Cuff(pair, piratePrisoner, securityOfficer, new EntityCoordinates(securityGrid, new Vector2(0.5f, 0.5f)));
        await SubscribePilot(pair, securityConsole, securityOfficer);

        var (confiscatedGrid, confiscatedConsole) = await CreateShuttle(pair, map, new Vector2(400f, 1000f),
            hostile: true);
        await SpawnCrew(pair, confiscatedGrid, faction: PirateFaction);
        await SpawnCrew(pair, confiscatedGrid, faction: PirateFaction);
        var confiscatingOfficer = await SpawnCrew(pair, confiscatedGrid, job: "SecurityOfficer");
        await SubscribePilot(pair, confiscatedConsole, confiscatingOfficer);

        var (guardedPirateGrid, _) = await CreateShuttle(pair, map, new Vector2(500f, 1000f), hostile: true);
        await SpawnCrew(pair, guardedPirateGrid, faction: PirateFaction);
        await SpawnCrew(pair, guardedPirateGrid, faction: PirateFaction);
        await SpawnCrew(pair, guardedPirateGrid, job: "SecurityOfficer");

        var (hostageGrid, hostageConsole) = await CreateShuttle(pair, map, new Vector2(600f, 1000f), hostile: true);
        var hostagePilot = await SpawnCrew(pair, hostageGrid, faction: PirateFaction);
        await SubscribePilot(pair, hostageConsole, hostagePilot);
        var cuffedOfficer = await SpawnCrew(pair, hostageGrid, job: "SecurityOfficer");
        await Cuff(pair, cuffedOfficer, hostagePilot, new EntityCoordinates(hostageGrid, new Vector2(0.5f, 0.5f)));

        var (cuffedPirateGrid, _) = await CreateShuttle(pair, map, new Vector2(700f, 1000f), hostile: true);
        var cuffedPirate = await SpawnCrew(pair, cuffedPirateGrid, faction: PirateFaction);
        var cuffer = await SpawnCrew(pair, cuffedPirateGrid, job: "SecurityOfficer");
        await Cuff(pair, cuffedPirate, cuffer, new EntityCoordinates(cuffedPirateGrid, new Vector2(0.5f, 0.5f)));

        var (emptyPirateGrid, _) = await CreateShuttle(pair, map, new Vector2(800f, 1000f), hostile: true);

        var (civilianGrid, civilianConsole) = await CreateShuttle(pair, map, new Vector2(900f, 1000f));
        var civilianPilot = await SpawnCrew(pair, civilianGrid, faction: PirateFaction);
        await SubscribePilot(pair, civilianConsole, civilianPilot);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(strike.IsHostileShuttle(pirateGrid), Is.True,
                    "pirate hull with a pirate pilot must be a target");
                Assert.That(strike.IsHostileShuttle(markerGrid), Is.True,
                    "a pre-placed pirate console must mark the hull as hostile");
                Assert.That(server.EntMan.HasComponent<SectorHostileShuttleComponent>(markerGrid), Is.True,
                    "the marker scan must tag the hull");
                Assert.That(strike.IsHostileShuttle(typanGrid), Is.True,
                    "Taipan hull with a Taipan pilot must be a target");
                Assert.That(strike.IsHostileShuttle(securityGrid), Is.False,
                    "a security shuttle with a pirate prisoner is not a target");
                Assert.That(strike.IsHostileShuttle(confiscatedGrid), Is.False,
                    "a pirate hull piloted by security is not a target");
                Assert.That(strike.IsHostileShuttle(guardedPirateGrid), Is.False,
                    "free security aboard without a hostile pilot vetoes the strike");
                Assert.That(strike.IsHostileShuttle(hostageGrid), Is.True,
                    "a cuffed security prisoner does not protect a pirate shuttle");
                Assert.That(strike.IsHostileShuttle(cuffedPirateGrid), Is.False,
                    "cuffed pirates are not crew");
                Assert.That(strike.IsHostileShuttle(emptyPirateGrid), Is.False,
                    "an empty pirate hull is not a target");
                Assert.That(strike.IsHostileShuttle(civilianGrid), Is.False,
                    "a civilian hull with a pirate pilot is not a target");
            });
        });

        await ResetState(pair, strike);
    }

    [Test]
    public async Task WarningStartsCancelsAndRestartsOnGreenZoneEntry()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var strike = server.System<SectorStrikeSystem>();
        var captions = client.System<LocationCaptionSystem>();
        var (center, radius) = await SetupGreenZone(pair, map);
        await server.WaitPost(() =>
        {
            strike.WarningDuration = TimeSpan.FromSeconds(120);
            strike.SoundLeadTime = TimeSpan.FromSeconds(5);
            strike.WarningBeepInterval = TimeSpan.FromMilliseconds(50);
            strike.ScanInterval = TimeSpan.Zero;
        });

        var (shuttle, console) = await CreateShuttle(pair, map, center + new Vector2(4f, 0f), hostile: true,
            tileRadius: 1);
        var pilot = await SpawnCrew(pair, shuttle, faction: PirateFaction);
        await SubscribePilot(pair, console, pilot);
        // Attach the local player before the sector scan starts, so the client has a local entity
        // when the first warning event arrives.
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, pilot, true));
        await pair.RunTicksSync(10);
        await SetSectorActive(pair, true);
        await PoolManager.WaitUntil(server, () => strike.TryGetWarning(shuttle, out _, out _), maxTicks: 300);
        await pair.RunTicksSync(10);

        await PoolManager.WaitUntil(server, () => strike.GetWarningSoundCount(shuttle) >= 2, maxTicks: 120);
        await server.WaitAssertion(() =>
        {
            Assert.That(strike.TryGetWarning(shuttle, out var remaining, out _), Is.True,
                "the server must track the warning");
            Assert.That(remaining, Is.GreaterThan(100f));
            Assert.That(strike.ActiveWarningCount, Is.EqualTo(1));
            Assert.That(strike.GetWarningSoundCount(shuttle), Is.GreaterThanOrEqualTo(2),
                "the countdown must play a start sound and periodic beeps");
        });
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WarningActive, Is.True, "the pirate shuttle in the green zone must show the countdown");
            Assert.That(captions.WarningRemaining, Is.GreaterThan(100f),
                "the countdown must start near 120 seconds");
        });

        var far = center + new Vector2(radius + SectorZoneSystem.GreenBuffer + 1000f, 0f);
        await server.WaitPost(() => server.System<SharedTransformSystem>().SetWorldPosition(shuttle, far));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(captions.WarningActive, Is.False,
            "leaving the green zone must cancel the countdown"));
        await server.WaitAssertion(() =>
        {
            Assert.That(strike.TryGetWarning(shuttle, out _, out _), Is.False);
            Assert.That(strike.ActiveWarningCount, Is.Zero);
        });

        await server.WaitPost(() => server.System<SharedTransformSystem>().SetWorldPosition(shuttle, center + new Vector2(4f, 0f)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WarningActive, Is.True, "re-entering the green zone must restart the countdown");
            Assert.That(captions.WarningRemaining, Is.GreaterThan(100f));
        });

        await ResetState(pair, strike);
    }

    [Test]
    public async Task StrikeDamagesOnlyTargetHostileShuttle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var strike = server.System<SectorStrikeSystem>();
        var maps = server.System<SharedMapSystem>();
        var entMan = server.EntMan;
        var (center, _) = await SetupGreenZone(pair, map);
        await SetSectorActive(pair, true);
        await server.WaitPost(() =>
        {
            strike.WarningDuration = TimeSpan.FromSeconds(1.2);
            strike.SoundLeadTime = TimeSpan.FromSeconds(0.3);
            strike.ScanInterval = TimeSpan.Zero;
        });

        var (target, targetConsole) = await CreateShuttle(pair, map, center + new Vector2(3f, 0f),
            hostile: true, tileRadius: 1, shield: true);
        var pilot = await SpawnCrew(pair, target, faction: PirateFaction);
        await SubscribePilot(pair, targetConsole, pilot);

        var (security, securityConsole) = await CreateShuttle(pair, map, center + new Vector2(6f, 0f),
            tileRadius: 1);
        var officer = await SpawnCrew(pair, security, job: "SecurityOfficer");
        await SubscribePilot(pair, securityConsole, officer);

        EntityUid targetWall = default;
        EntityUid securityWall = default;
        EntityUid stationWall = default;
        int targetTileType = default;
        int securityTileType = default;
        int stationTileType = default;
        await server.WaitPost(() =>
        {
            targetWall = entMan.SpawnEntity("WallReinforced", new EntityCoordinates(target, new Vector2(0.5f, 0.5f)));
            securityWall = entMan.SpawnEntity("WallReinforced", new EntityCoordinates(security, new Vector2(0.5f, 0.5f)));
            stationWall = entMan.SpawnEntity("WallReinforced", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            targetTileType = maps.GetTileRef(target, entMan.GetComponent<MapGridComponent>(target), Vector2i.Zero).Tile.TypeId;
            securityTileType = maps.GetTileRef(security, entMan.GetComponent<MapGridComponent>(security), Vector2i.Zero).Tile.TypeId;
            stationTileType = maps.GetTileRef(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero).Tile.TypeId;
        });

        await PoolManager.WaitUntil(server, () =>
        {
            if (!strike.TryGetWarning(target, out var remaining, out var soundPlayed))
                return false;
            return soundPlayed && remaining > 0f;
        }, maxTicks: 600);

        await PoolManager.WaitUntil(server, () =>
        {
            if (strike.TryGetWarning(target, out _, out _))
                return false;
            // The strike can break the last hull tile, and the server then deletes the empty grid.
            if (!entMan.TryGetComponent<MapGridComponent>(target, out var targetGrid))
                return true;
            if (!maps.TryGetTileRef(target, targetGrid, Vector2i.Zero, out var tileRef))
                return true;
            return tileRef.Tile.IsEmpty || tileRef.Tile.TypeId != targetTileType;
        }, maxTicks: 1200);
        await pair.RunTicksSync(30);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(strike.TryGetWarning(target, out _, out _), Is.False, "the strike must clear the warning");
                Assert.That(strike.ActiveWarningCount, Is.Zero);
                Assert.That(!entMan.EntityExists(pilot) ||
                            !entMan.TryGetComponent<MobStateComponent>(pilot, out var pilotState) ||
                            pilotState.CurrentState == MobState.Dead,
                    Is.True,
                    "the strike explosion must kill the hostile crew aboard the target shuttle");
                Assert.That(!entMan.EntityExists(targetWall) ||
                            entMan.GetComponent<DamageableComponent>(targetWall).TotalDamage >= 300,
                    Is.True, "the strike must severely damage or destroy reinforced target hull through its deflector shield");
                Assert.That(entMan.EntityExists(securityWall) &&
                            entMan.GetComponent<DamageableComponent>(securityWall).TotalDamage <= 0,
                    "a security shuttle in the blast radius must not be damaged");
                Assert.That(entMan.EntityExists(stationWall) &&
                            entMan.GetComponent<DamageableComponent>(stationWall).TotalDamage <= 0,
                    "the station in the blast radius must not be damaged");
                Assert.That(maps.GetTileRef(security, entMan.GetComponent<MapGridComponent>(security), Vector2i.Zero)
                    .Tile.TypeId, Is.EqualTo(securityTileType), "the security shuttle tiles must stay intact");
                Assert.That(maps.GetTileRef(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero).Tile.TypeId,
                    Is.EqualTo(stationTileType), "the station tiles must stay intact");
            });
        });

        await ResetState(pair, strike);
    }

    [Test]
    public async Task StrikeKillsCrewAwayFromGridImpactPoints()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var strike = server.System<SectorStrikeSystem>();
        var entMan = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var (center, _) = await SetupGreenZone(pair, map);
        await SetSectorActive(pair, true);
        await server.WaitPost(() =>
        {
            strike.WarningDuration = TimeSpan.FromSeconds(1.2);
            strike.SoundLeadTime = TimeSpan.FromSeconds(0.3);
            strike.ScanInterval = TimeSpan.Zero;
        });

        // A large open hull: the geometric grid of blast points leaves gaps, and a crew member in one
        // of them must still be hit by the strike.
        var (target, targetConsole) = await CreateShuttle(pair, map, center + new Vector2(60f, 0f),
            hostile: true, tileRadius: 40);
        var pilot = await SpawnCrew(pair, target, faction: PirateFaction);
        await server.WaitPost(() =>
            transform.SetCoordinates(pilot, new EntityCoordinates(target, new Vector2(0.5f, 8.5f))));
        await SubscribePilot(pair, targetConsole, pilot);

        await PoolManager.WaitUntil(server, () => strike.TryGetWarning(target, out _, out _), maxTicks: 600);
        await PoolManager.WaitUntil(server, () => !strike.TryGetWarning(target, out _, out _), maxTicks: 1800);
        await pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
            Assert.That(!entMan.EntityExists(pilot) ||
                        !entMan.TryGetComponent<MobStateComponent>(pilot, out var pilotState) ||
                        pilotState.CurrentState == MobState.Dead,
                Is.True,
                "the strike must kill hostile crew even when they are not next to an area blast point"));

        await ResetState(pair, strike);
    }

    private static async Task<(EntityUid Grid, EntityUid Console)> CreateShuttle(
        TestPair pair, TestMapData map, Vector2 worldPos, string consoleProto = "ComputerShuttle",
        bool hostile = false, bool typan = false, int tileRadius = 0, bool shield = false)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var shuttles = server.System<ShuttleSystem>();
        EntityUid grid = default;
        EntityUid console = default;
        await server.WaitPost(() =>
        {
            var gridEnt = maps.CreateGridEntity(map.MapId);
            grid = gridEnt.Owner;
            for (var x = -tileRadius; x <= tileRadius; x++)
            {
                for (var y = -tileRadius; y <= tileRadius; y++)
                    maps.SetTile(gridEnt, new Vector2i(x, y), map.Tile.Tile);
            }

            transform.SetWorldPosition(grid, worldPos);
            entMan.EnsureComponent<ShuttleComponent>(grid);
            shuttles.Enable(grid);
            if (shield)
            {
                var deflector = server.System<SectorDeflectorSystem>();
                var shieldComp = entMan.EnsureComponent<SectorDeflectorComponent>(grid);
                shieldComp.ShuttleTier = 1;
                deflector.RefreshBounds(grid, shieldComp);
                shieldComp.Powered = true;
                shieldComp.Health = 100_000f;
                shieldComp.MaxHealth = 100_000f;
                shieldComp.Broken = false;
            }
            if (hostile)
            {
                var comp = entMan.EnsureComponent<SectorHostileShuttleComponent>(grid);
                comp.Pirate = !typan;
                comp.Typan = typan;
            }

            console = entMan.SpawnEntity(consoleProto, new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
        });
        return (grid, console);
    }

    private static async Task<EntityUid> SpawnCrew(
        TestPair pair, EntityUid grid, string? job = null, string? faction = null, bool typan = false)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var minds = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var factions = server.System<NpcFactionSystem>();
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            var mind = minds.CreateMind(null);
            minds.TransferTo(mind.Owner, mob, mind: mind);
            if (job != null)
                roles.MindAddJobRole(mind.Owner, jobPrototype: job);
            if (faction != null)
                factions.AddFaction(mob, faction);
            if (typan)
                entMan.EnsureComponent<TypanWarFactionComponent>(mob).Side = TypanWarSide.Typan;
        });
        return mob;
    }

    private static async Task SubscribePilot(TestPair pair, EntityUid console, EntityUid pilot)
    {
        await pair.Server.WaitPost(() =>
        {
            var comp = pair.Server.EntMan.GetComponent<ShuttleConsoleComponent>(console);
            comp.SubscribedPilots.Add(pilot);
        });
    }

    private static async Task Cuff(TestPair pair, EntityUid target, EntityUid officer, EntityCoordinates coords)
    {
        await pair.Server.WaitPost(() =>
        {
            var entMan = pair.Server.EntMan;
            var cuffs = entMan.SpawnEntity("Handcuffs", coords);
            Assert.That(pair.Server.System<CuffableSystem>().TryAddNewCuffs(target, officer, cuffs), Is.True,
                "handcuffs must apply");
        });
    }

    private static async Task<(Vector2 Center, float Radius)> SetupGreenZone(TestPair pair, TestMapData map)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var stations = server.System<StationSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var center = Vector2.Zero;
        var radius = 0f;
        await server.WaitPost(() =>
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            var station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stations.AddGridToStation(station, map.Grid.Owner);
            var shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, shield);
            center = Vector2.Transform(shield.Center, transform.GetWorldMatrix(map.Grid.Owner));
            radius = shield.Radius;
        });
        return (center, radius);
    }

    private static async Task SetSectorActive(TestPair pair, bool active)
    {
        await pair.Server.WaitPost(() =>
        {
            var sector = pair.Server.System<SectorExpeditionSystem>();
            typeof(SectorExpeditionSystem).GetField("_layoutApplied", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(sector, active);
        });
    }

    private static async Task ResetState(TestPair pair, SectorStrikeSystem strike)
    {
        await pair.Server.WaitPost(() =>
        {
            strike.WarningDuration = TimeSpan.FromSeconds(120);
            strike.SoundLeadTime = TimeSpan.FromSeconds(5);
            strike.WarningBeepInterval = TimeSpan.FromSeconds(10);
            strike.ScanInterval = TimeSpan.FromSeconds(0.5);
        });
        await SetSectorActive(pair, false);
        await pair.RunTicksSync(2);
        await pair.CleanReturnAsync();
    }
}
