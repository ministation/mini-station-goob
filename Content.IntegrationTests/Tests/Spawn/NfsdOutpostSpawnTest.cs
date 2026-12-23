// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.Latejoin;
using Content.Server.GameTicking;
using Content.Server.Players.JobWhitelist;
using Content.Server.Roles.Jobs;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Spawn;

[TestFixture]
public sealed class NfsdOutpostSpawnTest
{
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";
    private static readonly ProtoId<JobPrototype> WardenHelper = "WardenHelper";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> SecurityOfficer = "SecurityOfficer";
    private static readonly ProtoId<JobPrototype> SecurityCadet = "SecurityCadet";
    private static readonly ProtoId<JobPrototype> HeadOfSecurity = "HeadOfSecurity";
    private static readonly ProtoId<JobPrototype> Captain = "Captain";
    private static readonly ProtoId<JobPrototype> AdventurerGuildMaster = "AdventurerGuildMaster";

    [Test]
    public async Task SecurityStaffSpawnAtSecurityOutpost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var spawning = server.System<StationSpawningSystem>();

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: true);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < 5; i++)
            {
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile);
                Assert.That(result, Is.Not.Null, "Pilot spawn returned no entity.");
                mobs.Add(result!.Value);
            }
            foreach (var job in new[] { WardenHelper, Passenger, SecurityOfficer, SecurityCadet })
            {
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile);
                Assert.That(result, Is.Not.Null, $"{job} spawn returned no entity.");
                mobs.Add(result!.Value);
            }
        });

        await server.WaitAssertion(() =>
        {
            // First five mobs are pilots, sixth is the warden helper, the rest are other jobs.
            for (var i = 0; i < 5; i++)
            {
                var pilot = mobs[i];
                var pos = xformSys.GetWorldPosition(pilot);
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.GetComponent<TransformComponent>(pilot).GridUid, Is.EqualTo(setup.OutpostGrid),
                        "Pilot must spawn on the security outpost grid.");
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(pilot), Is.False,
                        "Pilot must not spawn in a cryo pod.");
                    Assert.That(setup.PilotPositions.Any(p => (p - pos).Length() < 0.01f), Is.True,
                        "Pilot must spawn on one of the pilot spawn points.");
                });
            }

            var warden = mobs[5];
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(warden).GridUid, Is.EqualTo(setup.OutpostGrid),
                    "Warden helper must spawn on the security outpost grid.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(warden), Is.False,
                    "Warden helper must not spawn in a cryo pod.");
                Assert.That((xformSys.GetWorldPosition(warden) - setup.WardenPosition).Length() < 0.01f, Is.True,
                    "Warden helper must spawn on the warden helper spawn point.");
            });

            foreach (var other in mobs.Skip(6))
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(other), Is.True,
                        "Officers, cadets and other jobs must still spawn in a cryo pod without an outpost choice.");
                    Assert.That(entMan.GetComponent<TransformComponent>(other).GridUid, Is.Not.EqualTo(setup.OutpostGrid),
                        "Officers, cadets and other jobs must not spawn at the security outpost without an outpost choice.");
                });
            }
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LateJoinSecurityStaffSpawnOnChosenOutpostOrStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitAssertion(() => Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound)));

        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var lateJoinSpawns = server.System<LateJoinSpawnSystem>();
        var jobSystem = server.System<JobSystem>();
        var session = pair.Player;
        Assert.That(session, Is.Not.Null, "Connected pair must expose a player session.");

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: true);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        // Choosing the security outpost spawns security staff and pilots at their job markers.
        var outpostMobs = new List<(ProtoId<JobPrototype> Job, EntityUid Mob)>();
        await server.WaitPost(() =>
        {
            var jobs = new[]
            {
                Pilot,
                WardenHelper,
                SecurityOfficer,
                SecurityOfficer,
                SecurityCadet,
                SecurityCadet,
            };
            foreach (var job in jobs)
            {
                lateJoinSpawns.Set(session!.UserId, setup.OutpostGrid);
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile, player: session);
                Assert.That(result, Is.Not.Null, $"{job} spawn with an outpost choice returned no entity.");
                outpostMobs.Add((job, result!.Value));
            }
        });

        await server.WaitAssertion(() =>
        {
            foreach (var (job, mob) in outpostMobs)
            {
                var xform = entMan.GetComponent<TransformComponent>(mob);
                var pos = xformSys.GetWorldPosition(mob);
                Assert.Multiple(() =>
                {
                    Assert.That(xform.GridUid, Is.EqualTo(setup.OutpostGrid),
                        $"{job} who picked the outpost must spawn on the outpost grid.");
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.False,
                        $"{job} who picked the outpost must not spawn in a cryo pod.");
                });

                if (job == WardenHelper)
                    Assert.That((pos - setup.WardenPosition).Length() < 0.01f, Is.True,
                        "Warden helper must spawn on the warden helper spawn point.");
                else if (job == Pilot)
                    Assert.That(setup.PilotPositions.Any(p => (p - pos).Length() < 0.01f), Is.True,
                        "Pilot must spawn on one of the pilot spawn points.");
                else if (job == SecurityOfficer)
                    Assert.That(setup.OfficerPositions.Any(p => (p - pos).Length() < 0.01f), Is.True,
                        "Security officer must spawn on one of the security officer spawn points.");
                else if (job == SecurityCadet)
                    Assert.That(setup.CadetPositions.Any(p => (p - pos).Length() < 0.01f), Is.True,
                        "Security cadet must spawn on one of the security cadet spawn points.");
            }
        });

        // Choosing the station keeps officers and cadets in station cryo pods, not at the outpost.
        var stationMobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            foreach (var job in new[] { SecurityOfficer, SecurityCadet })
            {
                lateJoinSpawns.Set(session!.UserId, EntityUid.Invalid);
                var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile, player: session);
                Assert.That(result, Is.Not.Null, $"{job} spawn with a station choice returned no entity.");
                stationMobs.Add(result!.Value);
            }
        });

        await server.WaitAssertion(() =>
        {
            foreach (var mob in stationMobs)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.True,
                        "Security staff who picked the station must spawn in a station cryo pod.");
                    Assert.That(entMan.GetComponent<TransformComponent>(mob).GridUid, Is.Not.EqualTo(setup.OutpostGrid),
                        "Security staff who picked the station must not spawn at the security outpost.");
                });
            }
        });

        // The greeting supervisors depend on whether the mob stands on the security outpost grid.
        EntityUid outpostMob = default;
        EntityUid stationMob = default;
        await server.WaitPost(() =>
        {
            outpostMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(setup.OutpostGrid, new Vector2(0.5f, 0.5f)));
            stationMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, new Vector2(2.5f, 2.5f)));
        });

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var pilot = prototypes.Index<JobPrototype>(Pilot);
            var warden = prototypes.Index<JobPrototype>(WardenHelper);
            var officer = prototypes.Index<JobPrototype>(SecurityOfficer);
            var cadet = prototypes.Index<JobPrototype>(SecurityCadet);
            var hos = prototypes.Index<JobPrototype>(HeadOfSecurity);

            Assert.Multiple(() =>
            {
                Assert.That(jobSystem.GetSupervisors(outpostMob, pilot).Id, Is.EqualTo("job-supervisors-warden-helper"),
                    "Pilots at the security outpost answer to the warden assistant.");
                Assert.That(jobSystem.GetSupervisors(outpostMob, officer).Id, Is.EqualTo("job-supervisors-warden-helper"),
                    "Security officers at the security outpost answer to the warden assistant.");
                Assert.That(jobSystem.GetSupervisors(outpostMob, cadet).Id, Is.EqualTo("job-supervisors-warden-helper"),
                    "Security cadets at the security outpost answer to the warden assistant.");
                Assert.That(jobSystem.GetSupervisors(outpostMob, warden).Id, Is.EqualTo("job-supervisors-command"),
                    "Warden helpers at the security outpost answer to command.");
                Assert.That(jobSystem.GetSupervisors(outpostMob, hos).Id, Is.EqualTo("job-supervisors-captain"),
                    "Head of Security must still answer to the Captain.");

                Assert.That(jobSystem.GetSupervisors(stationMob, officer).Id, Is.EqualTo("job-supervisors-hos"),
                    "Security officers on the station must still answer to the Head of Security.");
                Assert.That(jobSystem.GetSupervisors(stationMob, cadet).Id, Is.EqualTo("job-supervisors-security"),
                    "Security cadets on the station must still answer to security.");
                Assert.That(jobSystem.GetSupervisors(stationMob, pilot).Id, Is.EqualTo("job-supervisors-hos"),
                    "Pilots on the station must still answer to the Head of Security.");
                Assert.That(jobSystem.GetSupervisors(stationMob, warden).Id, Is.EqualTo("job-supervisors-command"),
                    "Warden helpers answer to command by default.");
            });

            Assert.That(Loc.TryGetString("job-supervisors-warden-helper", out var wardenSupervisors)
                && !string.IsNullOrEmpty(wardenSupervisors), Is.True,
                "Warden helper supervisors localization key must exist.");
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PilotsFallBackToCryoWithoutSecurityOutpost()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var spawning = server.System<StationSpawningSystem>();

        var setup = await CreateNfsdStation(pair, map, withSecurityOutpost: false);
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        var mobs = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            foreach (var job in new[] { Pilot, WardenHelper })
            {
                for (var i = 0; i < 3; i++)
                {
                    var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile);
                    Assert.That(result, Is.Not.Null, $"{job} spawn returned no entity.");
                    mobs.Add(result!.Value);
                }
            }
        });

        await server.WaitAssertion(() =>
        {
            foreach (var mob in mobs)
            {
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.True,
                    "Pilots and warden helpers must fall back to cryo when the grid has no security outpost marker.");
            }
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NfsdMapHasOutpostSpawnMarkers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var mapLoader = server.System<MapLoaderSystem>();
            var mapSystem = server.System<SharedMapSystem>();
            mapSystem.CreateMap(out var mapId);
            Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath("/Maps/_NF/POI/nfsd.yml"), out var grid), Is.True,
                "nfsd.yml must load as a grid.");

            var counts = new Dictionary<string, int>();
            var points = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
            while (points.MoveNext(out _, out var spawnPoint, out var xform))
            {
                if (xform.GridUid != grid!.Value.Owner || spawnPoint.Job is not { } job)
                    continue;

                counts[job.Id] = counts.GetValueOrDefault(job.Id) + 1;
            }

            Assert.Multiple(() =>
            {
                Assert.That(counts.GetValueOrDefault(Pilot.Id), Is.EqualTo(5), "Pilot spawn points");
                Assert.That(counts.GetValueOrDefault(WardenHelper.Id), Is.EqualTo(1), "Warden helper spawn points");
                Assert.That(counts.GetValueOrDefault(SecurityOfficer.Id), Is.EqualTo(2), "Security officer spawn points");
                Assert.That(counts.GetValueOrDefault(SecurityCadet.Id), Is.EqualTo(2), "Security cadet spawn points");
            });

            mapSystem.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HeadOfSecurityIsWhitelisted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var whitelists = server.ResolveDependency<JobWhitelistManager>();

        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, true);
        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan.Index<JobPrototype>(HeadOfSecurity);
            Assert.Multiple(() =>
            {
                Assert.That(proto.Whitelisted, Is.True, "Head of Security must require a whitelist.");
                Assert.That(whitelists.IsAllowed(session, HeadOfSecurity), Is.False,
                    "A player without the whitelist must not be allowed to take Head of Security.");
                Assert.That(whitelists.IsAllowed(session, SecurityOfficer), Is.True,
                    "Non-whitelisted jobs must remain available.");
            });
        });

        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, false);
        await server.WaitAssertion(() =>
        {
            Assert.That(whitelists.IsAllowed(session, HeadOfSecurity), Is.True,
                "Disabling the role whitelist CVar must allow Head of Security again.");
        });
        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, true);

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CaptainAndGuildMasterAreWhitelisted()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var session = server.ResolveDependency<IPlayerManager>().Sessions.Single();
        var whitelists = server.ResolveDependency<JobWhitelistManager>();

        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, true);
        await server.WaitAssertion(() =>
        {
            var captain = server.ProtoMan.Index<JobPrototype>(Captain);
            var guildMaster = server.ProtoMan.Index<JobPrototype>(AdventurerGuildMaster);
            Assert.Multiple(() =>
            {
                Assert.That(captain.Whitelisted, Is.True, "Captain must require a whitelist.");
                Assert.That(guildMaster.Whitelisted, Is.True, "Adventurer guild master must require a whitelist.");
                Assert.That(whitelists.IsAllowed(session, Captain), Is.False,
                    "A player without the whitelist must not be allowed to take Captain.");
                Assert.That(whitelists.IsAllowed(session, AdventurerGuildMaster), Is.False,
                    "A player without the whitelist must not be allowed to take AdventurerGuildMaster.");
                Assert.That(whitelists.IsAllowed(session, Passenger), Is.True,
                    "Non-whitelisted jobs must remain available.");
            });
        });

        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, false);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(whitelists.IsAllowed(session, Captain), Is.True,
                    "Disabling the role whitelist CVar must allow Captain again.");
                Assert.That(whitelists.IsAllowed(session, AdventurerGuildMaster), Is.True,
                    "Disabling the role whitelist CVar must allow AdventurerGuildMaster again.");
            });
        });
        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, true);

        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid OutpostGrid, List<Vector2> PilotPositions, Vector2 WardenPosition, List<Vector2> OfficerPositions, List<Vector2> CadetPositions)> CreateNfsdStation(
        TestPair pair,
        TestMapData map,
        bool withSecurityOutpost)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpostGrid = default;
        var pilotPositions = new List<Vector2>();
        var wardenPosition = Vector2.Zero;
        var officerPositions = new List<Vector2>();
        var cadetPositions = new List<Vector2>();

        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = -6; x <= 6; x++)
            {
                for (var y = -6; y <= 6; y++)
                    mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSys.AddGridToStation(station, grid.Owner);
            entMan.SpawnEntity("CryogenicSleepUnitSpawner", mapSys.GridTileToLocal(grid.Owner, grid.Comp, Vector2i.Zero));

            var outpost = mapSys.CreateGridEntity(map.MapId);
            outpostGrid = outpost.Owner;
            xformSys.SetWorldPosition(outpost.Owner, new Vector2(30f, 0f));
            for (var x = -3; x <= 5; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(outpost.Owner, outpost.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            if (withSecurityOutpost)
            {
                entMan.AddComponent<SecurityOutpostComponent>(outpostGrid);
                var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(outpostGrid);
                lateJoin.Name = "latejoin-outpost-security-name";
                lateJoin.Jobs = new List<ProtoId<JobPrototype>> { WardenHelper, SecurityOfficer, SecurityCadet, Pilot };
                lateJoin.JobCounts = new Dictionary<ProtoId<JobPrototype>, int>
                {
                    [SecurityOfficer] = 2,
                    [SecurityCadet] = 2,
                };
            }

            stationSys.AddGridToStation(station, outpostGrid);

            var pilotTiles = new[]
            {
                new Vector2i(0, 0),
                new Vector2i(1, 0),
                new Vector2i(2, 0),
                new Vector2i(0, 1),
                new Vector2i(1, 1),
            };
            foreach (var tile in pilotTiles)
            {
                var marker = entMan.SpawnEntity("SpawnPointPilot", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, tile));
                pilotPositions.Add(xformSys.GetWorldPosition(marker));
            }

            var wardenMarker = entMan.SpawnEntity("SpawnPointWardenHelper", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, new Vector2i(3, 0)));
            wardenPosition = xformSys.GetWorldPosition(wardenMarker);

            var officerTiles = new[] { new Vector2i(4, 0), new Vector2i(4, 1) };
            foreach (var tile in officerTiles)
            {
                var marker = entMan.SpawnEntity("SpawnPointSecurityOfficer", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, tile));
                officerPositions.Add(xformSys.GetWorldPosition(marker));
            }

            var cadetTiles = new[] { new Vector2i(3, 1), new Vector2i(3, 2) };
            foreach (var tile in cadetTiles)
            {
                var marker = entMan.SpawnEntity("SpawnPointSecurityCadet", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, tile));
                cadetPositions.Add(xformSys.GetWorldPosition(marker));
            }
        });

        return (station, outpostGrid, pilotPositions, wardenPosition, officerPositions, cadetPositions);
    }
}
