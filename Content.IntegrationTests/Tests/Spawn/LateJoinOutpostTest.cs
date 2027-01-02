// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.GameTicking.Managers;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.Latejoin;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Spawn;

[TestFixture]
public sealed class LateJoinOutpostTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";
    private static readonly ProtoId<JobPrototype> WardenHelper = "WardenHelper";

    private const string NtFlagIcon = "/Textures/Structures/Wallmounts/flags.rsi/NT_flag.png";
    private const string BlankFlagIcon = "/Textures/Structures/Wallmounts/flags.rsi/blank_flag.png";

    [Test]
    public async Task OutpostIsListedAsLateJoinStation()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();

        var setup = await CreateStationWithOutpost(
            pair,
            map,
            new ResPath(NtFlagIcon),
            new[] { Pilot, WardenHelper },
            withSecurityOutpost: true,
            jobCounts: new Dictionary<ProtoId<JobPrototype>, int> { [Pilot] = 2 });

        var serverEntMan = server.EntMan;
        NetEntity netStation = default;
        NetEntity netOutpost = default;
        var expectedOutpostName = string.Empty;
        var stationKeepsWardenSlot = false;
        await server.WaitPost(() =>
        {
            netStation = serverEntMan.GetNetEntity(setup.Station);
            netOutpost = serverEntMan.GetNetEntity(setup.OutpostGrid);
            expectedOutpostName = Loc.GetString("latejoin-outpost-security-name");
            stationKeepsWardenSlot = server.System<StationJobsSystem>().TryGetJobSlot(setup.Station, WardenHelper, out var slots) && slots == 2;
        });

        await pair.RunTicksSync(10);

        var clientTicker = client.System<ClientGameTicker>();
        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(clientTicker.OutpostStations.Contains(netOutpost), Is.True,
                    "Outpost must be flagged as a pseudo-station.");
                Assert.That(clientTicker.OutpostStations.Contains(netStation), Is.False,
                    "Regular station must not be flagged as an outpost.");
                Assert.That(clientTicker.StationNames[netOutpost], Is.EqualTo(expectedOutpostName),
                    "Outpost must be listed under its localized name.");
                Assert.That(clientTicker.StationIcons[netOutpost], Is.EqualTo(NtFlagIcon),
                    "Security outpost must use the NT flag.");
                Assert.That(clientTicker.StationIcons[netStation], Is.EqualTo(NtFlagIcon),
                    "Nanotrasen stations must use the NT flag.");
            });

            Assert.That(clientTicker.JobsAvailable.TryGetValue(netOutpost, out var outpostJobs), Is.True,
                "Outpost must expose its job slots.");
            Assert.Multiple(() =>
            {
                Assert.That(outpostJobs!.Keys, Is.EquivalentTo(new[] { Pilot, WardenHelper }),
                    "Outpost must expose only the jobs listed in LateJoinOutpostComponent.");
                Assert.That(outpostJobs[Pilot], Is.EqualTo(2),
                    "Outpost job counts must be capped by LateJoinOutpostComponent.JobCounts.");
                Assert.That(outpostJobs[WardenHelper], Is.EqualTo(2));
                Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(WardenHelper), Is.False,
                    "WardenHelper must be advertised only at the outpost.");
            });
        });

        Assert.That(stationKeepsWardenSlot, Is.True,
            "Station must keep its WardenHelper slot for spawning at the outpost.");

        // Removing the component must refresh the list on the client.
        await server.WaitPost(() => serverEntMan.RemoveComponent<LateJoinOutpostComponent>(setup.OutpostGrid));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(clientTicker.OutpostStations.Contains(netOutpost), Is.False,
                    "Removing LateJoinOutpostComponent must remove the pseudo-station.");
                Assert.That(clientTicker.JobsAvailable.ContainsKey(netOutpost), Is.False,
                    "Removed outpost must not expose job slots anymore.");
                Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(WardenHelper), Is.True,
                    "Station must advertise WardenHelper again once no outpost offers it.");
            });
        });

        await server.WaitPost(() => serverEntMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExhaustedOutpostRolesStayListedWithZeroSlots()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        ProtoId<JobPrototype> crew = "NFPirate";
        ProtoId<JobPrototype> guildMaster = "AdventurerGuildMaster";

        var setup = await CreateStationWithOutpost(
            pair,
            map,
            new ResPath(BlankFlagIcon),
            new[] { Pilot, WardenHelper, crew, guildMaster },
            withSecurityOutpost: false,
            jobCounts: new Dictionary<ProtoId<JobPrototype>, int> { [Pilot] = 2, [crew] = 1 });

        var serverEntMan = server.EntMan;
        NetEntity netStation = default;
        NetEntity netOutpost = default;
        await server.WaitPost(() =>
        {
            netStation = serverEntMan.GetNetEntity(setup.Station);
            netOutpost = serverEntMan.GetNetEntity(setup.OutpostGrid);
        });
        await pair.RunTicksSync(10);

        var clientTicker = client.System<ClientGameTicker>();
        await client.WaitAssertion(() =>
        {
            Assert.That(clientTicker.JobsAvailable.TryGetValue(netOutpost, out var outpostJobs), Is.True,
                "Outpost must expose its job slots.");
            Assert.Multiple(() =>
            {
                Assert.That(outpostJobs!.Keys, Is.EquivalentTo(new[] { Pilot, WardenHelper, crew, guildMaster }),
                    "Outpost must list every job from LateJoinOutpostComponent.Jobs.");
                Assert.That(outpostJobs[Pilot], Is.EqualTo(2));
                Assert.That(outpostJobs[WardenHelper], Is.EqualTo(2));
                Assert.That(outpostJobs[crew], Is.EqualTo(1));
                Assert.That(outpostJobs[guildMaster], Is.EqualTo(0),
                    "A job with no station slot and no outpost slot limit must be listed as exhausted.");
            });
        });

        // Exhaust every role: station-backed jobs by draining station slots,
        // and the outpost-only pirate pool through its own consumed slots.
        await server.WaitPost(() =>
        {
            var stationJobs = server.System<StationJobsSystem>();
            Assert.That(stationJobs.TrySetJobSlot(setup.Station, Pilot, 0), Is.True);
            Assert.That(stationJobs.TrySetJobSlot(setup.Station, WardenHelper, 0), Is.True);
            Assert.That(stationJobs.TryConsumeOutpostJobSlot(setup.OutpostGrid, crew), Is.True);
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(clientTicker.StationNames.ContainsKey(netOutpost), Is.True,
                "Outpost must stay in the late-join station list when all its roles are exhausted.");
            Assert.That(clientTicker.OutpostStations.Contains(netOutpost), Is.True,
                "Exhausted outpost must stay flagged as an outpost.");
            Assert.That(clientTicker.JobsAvailable.TryGetValue(netOutpost, out var outpostJobs), Is.True,
                "Exhausted outpost must keep its job entries.");
            Assert.Multiple(() =>
            {
                Assert.That(outpostJobs!.Keys, Is.EquivalentTo(new[] { Pilot, WardenHelper, crew, guildMaster }),
                    "Exhausted roles must stay listed instead of disappearing.");
                Assert.That(outpostJobs[Pilot], Is.EqualTo(0),
                    "Exhausted outpost role must advertise zero slots.");
                Assert.That(outpostJobs[WardenHelper], Is.EqualTo(0),
                    "Exhausted outpost-only role must advertise zero slots.");
                Assert.That(outpostJobs[crew], Is.EqualTo(0),
                    "Exhausted outpost-only job pool must advertise zero slots.");
                Assert.That(outpostJobs[guildMaster], Is.EqualTo(0));
                Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(WardenHelper), Is.False,
                    "Outpost-only roles must stay off the station late-join list.");
                Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(crew), Is.False,
                    "Outpost-only pirate roles must stay off the station late-join list.");
                Assert.That(clientTicker.JobsAvailable[netStation].TryGetValue(Pilot, out var stationPilot), Is.True);
                Assert.That(stationPilot, Is.EqualTo(0),
                    "Station roles must keep advertising zero slots too.");
            });
        });

        await server.WaitPost(() => serverEntMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExplicitLateJoinChoiceSpawnsOnOutpostOrInStationCryo()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var setup = await CreateStationWithOutpost(
            pair,
            map,
            new ResPath(NtFlagIcon),
            new[] { Pilot, WardenHelper },
            withSecurityOutpost: true);

        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var lateJoinSpawns = server.System<LateJoinSpawnSystem>();
        var session = pair.Player;
        Assert.That(session, Is.Not.Null, "Connected pair must expose a player session.");

        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());

        // Choosing the outpost spawns the pilot at the outpost's pilot marker.
        EntityUid outpostMob = default;
        await server.WaitPost(() =>
        {
            lateJoinSpawns.Set(session!.UserId, setup.OutpostGrid);
            var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile, player: session);
            Assert.That(result, Is.Not.Null, "Pilot spawn with an outpost choice returned no entity.");
            outpostMob = result!.Value;
        });

        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(outpostMob);
            Assert.Multiple(() =>
            {
                Assert.That(xform.GridUid, Is.EqualTo(setup.OutpostGrid),
                    "Pilot who picked the outpost must spawn on the outpost grid.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(outpostMob), Is.False,
                    "Pilot who picked the outpost must not spawn in a cryo pod.");
                Assert.That((xformSys.GetWorldPosition(outpostMob) - setup.MarkerPosition).Length() < 0.01f, Is.True,
                    "Pilot must spawn on the outpost's pilot spawn point.");
            });
        });

        var outpostChoiceConsumed = false;
        await server.WaitAssertion(() =>
        {
            outpostChoiceConsumed = !lateJoinSpawns.TryTake(session!.UserId, out _);
        });
        Assert.That(outpostChoiceConsumed, Is.True, "Outpost spawn choice must be consumed once.");

        // Choosing the station must put the pilot in the station cryo pod, not at the security outpost,
        // even though a Pilot would otherwise always be redirected to the security outpost.
        EntityUid cryoMob = default;
        await server.WaitPost(() =>
        {
            lateJoinSpawns.Set(session!.UserId, EntityUid.Invalid);
            var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile, player: session);
            Assert.That(result, Is.Not.Null, "Pilot spawn with a station choice returned no entity.");
            cryoMob = result!.Value;
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(cryoMob), Is.True,
                    "Pilot who picked the station must spawn in a station cryo pod.");
                Assert.That(entMan.GetComponent<TransformComponent>(cryoMob).GridUid, Is.Not.EqualTo(setup.OutpostGrid),
                    "Pilot who picked the station must not spawn at the outpost.");
            });
        });

        // Without a pending choice the old automatic behavior is preserved.
        EntityUid defaultMob = default;
        await server.WaitPost(() =>
        {
            var result = spawning.SpawnPlayerCharacterOnStation(setup.Station, Pilot, profile);
            Assert.That(result, Is.Not.Null, "Pilot spawn without a choice returned no entity.");
            defaultMob = result!.Value;
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(defaultMob).GridUid, Is.EqualTo(setup.OutpostGrid),
                    "Without a choice, a Pilot must still spawn at the security outpost.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(defaultMob), Is.False,
                    "Without a choice, a Pilot must not spawn in a cryo pod.");
            });
        });

        await server.WaitPost(() => entMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task GuildMasterSpawnsAtTradeMallAtRoundStartAndLateJoin()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        ProtoId<JobPrototype> job = "AdventurerGuildMaster";
        var setup = await CreateStationWithOutpost(pair, map,
            new ResPath(BlankFlagIcon),
            new[] { Passenger, job }, withSecurityOutpost: false);

        NetEntity station = default;
        NetEntity outpost = default;
        await server.WaitPost(() =>
        {
            station = server.EntMan.GetNetEntity(setup.Station);
            outpost = server.EntMan.GetNetEntity(setup.OutpostGrid);
            server.EntMan.AddComponent<AdventurerOutpostComponent>(setup.OutpostGrid);
            server.System<StationJobsSystem>().TrySetJobSlot(setup.Station, job, 1, true);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            var ticker = pair.Client.System<ClientGameTicker>();
            var jobs = ticker.JobsAvailable;
            Assert.That(jobs[outpost][job], Is.EqualTo(1));
            Assert.That(jobs[station].ContainsKey(job), Is.False);
            Assert.That(jobs[station].ContainsKey(Passenger), Is.True);
            Assert.That(ticker.StationIcons[outpost], Is.EqualTo(BlankFlagIcon),
                "Trade outpost must use the blank flag.");
            Assert.That(ticker.StationIcons[station], Is.EqualTo(NtFlagIcon),
                "Nanotrasen stations must use the NT flag.");
        });

        await server.WaitAssertion(() =>
        {
            var em = server.EntMan;
            var spawning = server.System<StationSpawningSystem>();
            var choices = server.System<LateJoinSpawnSystem>();
            var xformSys = server.System<SharedTransformSystem>();
            var session = pair.Player!;
            var guildMarker = em.SpawnEntity("SpawnPointAdventurerGuildMaster", new EntityCoordinates(setup.OutpostGrid, 1.5f, 1.5f));
            em.SpawnEntity("SpawnPointPassenger", new EntityCoordinates(setup.OutpostGrid, 0.5f, 0.5f));
            var guildMarkerPosition = xformSys.GetWorldPosition(guildMarker);
            var profile = HumanoidCharacterProfile.Random();

            foreach (var late in new[] { false, true })
            {
                if (late)
                    choices.Set(session.UserId, setup.OutpostGrid);
                var mob = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile,
                    player: late ? session : null);
                Assert.That(mob, Is.Not.Null);
                Assert.That(em.GetComponent<TransformComponent>(mob!.Value).GridUid, Is.EqualTo(setup.OutpostGrid));
                Assert.That((xformSys.GetWorldPosition(mob.Value) - guildMarkerPosition).Length() < 0.01f, Is.True,
                    "Guild master must spawn on the trade outpost's guild master marker.");
                Assert.That(em.HasComponent<CryostorageContainedComponent>(mob.Value), Is.False);
                Assert.That(choices.TryTake(session.UserId, out _), Is.False);
            }

            // Without the dedicated marker, the outpost's passenger markers are still used.
            em.DeleteEntity(guildMarker);
            var fallback = spawning.SpawnPlayerCharacterOnStation(setup.Station, job, profile);
            Assert.That(fallback, Is.Not.Null);
            Assert.That(em.GetComponent<TransformComponent>(fallback!.Value).GridUid, Is.EqualTo(setup.OutpostGrid));
            Assert.That(em.HasComponent<CryostorageContainedComponent>(fallback.Value), Is.False);
        });

        await server.WaitPost(() => server.EntMan.DeleteEntity(setup.Station));
        await pair.CleanReturnAsync();
    }

    private static async Task<(EntityUid Station, EntityUid OutpostGrid, Vector2 MarkerPosition)> CreateStationWithOutpost(
        TestPair pair,
        TestMapData map,
        ResPath icon,
        IReadOnlyList<ProtoId<JobPrototype>> outpostJobs,
        bool withSecurityOutpost,
        IReadOnlyDictionary<ProtoId<JobPrototype>, int>? jobCounts = null)
    {
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var stationJobs = server.System<StationJobsSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpostGrid = default;
        var markerPosition = Vector2.Zero;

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

            // Outpost pseudo-stations borrow job slots from the owning station.
            stationJobs.TrySetJobSlot(station, Passenger, 5, true);
            stationJobs.TrySetJobSlot(station, Pilot, 5, true);
            stationJobs.TrySetJobSlot(station, WardenHelper, 2, true);

            var outpost = mapSys.CreateGridEntity(map.MapId);
            outpostGrid = outpost.Owner;
            xformSys.SetWorldPosition(outpost.Owner, new Vector2(30f, 0f));
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(outpost.Owner, outpost.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            stationSys.AddGridToStation(station, outpostGrid);
            if (withSecurityOutpost)
                entMan.AddComponent<SecurityOutpostComponent>(outpostGrid);

            var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(outpostGrid);
            lateJoin.Name = "latejoin-outpost-security-name";
            lateJoin.Icon = icon;
            lateJoin.Jobs = new List<ProtoId<JobPrototype>>(outpostJobs);
            if (jobCounts != null)
            {
                foreach (var (job, count) in jobCounts)
                    lateJoin.JobCounts[job] = count;
            }

            var marker = entMan.SpawnEntity("SpawnPointPilot", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, Vector2i.Zero));
            markerPosition = xformSys.GetWorldPosition(marker);
        });

        return (station, outpostGrid, markerPosition);
    }
}
