// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.Client.GameTicking.Managers;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.Latejoin;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Pirate;

[TestFixture]
public sealed class PirateCoveMapTest
{
    private static readonly ProtoId<JobPrototype> Crew = "NFPirate";
    private static readonly ProtoId<JobPrototype> Captain = "NFPirateCaptain";
    private static readonly ProtoId<JobPrototype> FirstMate = "NFPirateFirstMate";

    private const string PirateFlagIcon = "/Textures/Structures/Wallmounts/flags.rsi/pirate_flag.png";

    [Test]
    public async Task CoveMapLoadsWithMarkersConsolesAndLockers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            mapSystem.CreateMap(out var mapId);
            Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath("/Maps/_NF/POI/cove.yml"), out var grid), Is.True,
                "Pirate Cove map must load.");
            var gridUid = grid!.Value.Owner;

            var entities = new HashSet<string>();
            var spawnJobs = new HashSet<ProtoId<JobPrototype>>();
            var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var meta, out var xform))
            {
                if (xform.GridUid != gridUid)
                    continue;

                if (meta.EntityPrototype?.ID is { } id)
                    entities.Add(id);

                if (entMan.TryGetComponent<SpawnPointComponent>(uid, out var spawn) && spawn.Job is { } job)
                    spawnJobs.Add(job);
            }

            Assert.Multiple(() =>
            {
                Assert.That(entities, Does.Contain("SpawnPointNFPirate"));
                Assert.That(entities, Does.Contain("SpawnPointNFPirateCaptain"));
                Assert.That(entities, Does.Contain("SpawnPointNFPirateFirstMate"));
                Assert.That(entities, Does.Contain("ComputerPirateBounty"));
                Assert.That(entities, Does.Contain("ComputerPirateBountyRedemption"));
                Assert.That(entities, Does.Contain("ContrabandPalletPirate"));
                Assert.That(entities, Does.Contain("ComputerContrabandPalletConsolePirate"));
                Assert.That(entities, Does.Contain("ContrabandAppraisalToolPirate"));
                Assert.That(entities, Does.Contain("ComputerWallmountBlackMarketBankATM"));
                Assert.That(entities, Does.Contain("ComputerShipyardBlackMarket"));
                Assert.That(entities, Does.Contain("SuitStorageWallmountEVAPirate"));
                Assert.That(entities, Does.Contain("SuitStorageWallmountPirateCap"));
                Assert.That(entities, Does.Contain("VendingMachineYarrrDrobe"));
                Assert.That(entities, Does.Contain("CratePirateChestCaptain"));
                Assert.That(entities, Does.Contain("NFPouchPirate"));
                Assert.That(entities, Does.Contain("TelecomServerFilledFreelance"));
                Assert.That(entities, Does.Contain("AirlockPirateGlassLocked"));
                Assert.That(entities, Does.Contain("AirlockExternalGlassPirateLocked"));
                Assert.That(entities, Does.Contain("AirlockHatchPirateLocked"));
                Assert.That(entities, Does.Contain("AirlockShuttleSyndicatePirateLocked"));
                Assert.That(entities, Does.Contain("ComputerTabletopIFFPOI"));
                Assert.That(entities, Does.Contain("FaxMachineNFCove"));
                Assert.That(entities, Does.Contain("SpawnMobCatClarpy"));
                Assert.That(entities, Does.Contain("WoodenKegWine"));
                Assert.That(entities, Does.Contain("DrinkKegWood"));
                Assert.That(entities, Does.Contain("TableWoodReinforced"));
                Assert.That(entities, Does.Contain("WallWoodDiagonal"));
                Assert.That(entities, Does.Contain("CryogenicSleepUnit"));
                Assert.That(entities, Does.Contain("ComputerPalletConsole"));
                Assert.That(entities, Does.Contain("ComputerTabletopCargoOrders"));
                Assert.That(entities, Does.Contain("CargoTelepad"));
                Assert.That(entities, Does.Contain("VendingMachineTankDispenserEVAPOI"));
                Assert.That(entities, Does.Not.Contain("VendingMachineEngivendPOI"));
                Assert.That(entities, Does.Not.Contain("VendingMachineYouToolPOI"));
                Assert.That(entities, Does.Contain("VendingMachineFuelVend"));
                Assert.That(entities, Does.Contain("VendingMachineCiviMedPlus"));
                Assert.That(entities, Does.Contain("VendingMachineAstroVendPOI"));
                Assert.That(entities, Does.Contain("VendingMachineSalvagePOI"));
                Assert.That(entities, Does.Contain("VendingMachineFlatpackVend"));
                Assert.That(entities, Does.Contain("VendingMachineVendomatPOI"));
            });

            Assert.Multiple(() =>
            {
                Assert.That(spawnJobs.Contains(Crew), Is.True, "Cove must have a pirate crew spawn marker.");
                Assert.That(spawnJobs.Contains(Captain), Is.True, "Cove must have a pirate captain spawn marker.");
                Assert.That(spawnJobs.Contains(FirstMate), Is.True, "Cove must have a pirate first mate spawn marker.");
            });

            mapSystem.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PirateCoveOutpostOnlyJobsExposeAndConsumeSlots()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var stationJobs = server.System<StationJobsSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpostGrid = default;
        var crewPosition = Vector2.Zero;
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
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(outpost.Owner, outpost.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            stationSys.AddGridToStation(station, outpostGrid);
            entMan.AddComponent<PirateOutpostComponent>(outpostGrid);
            var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(outpostGrid);
            lateJoin.Name = "latejoin-outpost-pirate-name";
            lateJoin.Icon = new ResPath(PirateFlagIcon);
            lateJoin.Jobs = new List<ProtoId<JobPrototype>> { Captain, FirstMate, Crew };
            lateJoin.JobCounts = new Dictionary<ProtoId<JobPrototype>, int>
            {
                [Captain] = 1,
                [FirstMate] = 1,
                [Crew] = 3,
            };

            var marker = entMan.SpawnEntity("SpawnPointNFPirate", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, new Vector2i(0, 0)));
            crewPosition = xformSys.GetWorldPosition(marker);
            entMan.SpawnEntity("SpawnPointNFPirateCaptain", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, new Vector2i(1, 0)));
            entMan.SpawnEntity("SpawnPointNFPirateFirstMate", mapSys.GridTileToLocal(outpostGrid, outpost.Comp, new Vector2i(2, 0)));
        });

        NetEntity netStation = default;
        NetEntity netOutpost = default;
        await server.WaitPost(() =>
        {
            netStation = entMan.GetNetEntity(station);
            netOutpost = entMan.GetNetEntity(outpostGrid);
        });
        await pair.RunTicksSync(10);

        var clientTicker = pair.Client.System<ClientGameTicker>();
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(clientTicker.JobsAvailable.TryGetValue(netOutpost, out var outpostJobs), Is.True,
                "Pirate Cove must expose its jobs.");
            Assert.Multiple(() =>
            {
                Assert.That(clientTicker.OutpostStations.Contains(netOutpost), Is.True,
                    "Pirate Cove must be listed as a late-join outpost.");
                Assert.That(clientTicker.StationIcons[netOutpost], Is.EqualTo(PirateFlagIcon),
                    "Pirate Cove must use the pirate flag icon.");
            });
            Assert.Multiple(() =>
            {
                Assert.That(outpostJobs!.Keys, Is.EquivalentTo(new[] { Captain, FirstMate, Crew }),
                    "Pirate Cove must advertise only its outpost jobs.");
                Assert.That(outpostJobs[Captain], Is.EqualTo(1));
                Assert.That(outpostJobs[FirstMate], Is.EqualTo(1));
                Assert.That(outpostJobs[Crew], Is.EqualTo(3));
                Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(Crew), Is.False,
                    "Pirate jobs must not be advertised on the station itself.");
            });
        });

        // Outpost-only job slots are consumed on the outpost and refresh the late-join list.
        await server.WaitAssertion(() =>
        {
            Assert.That(stationJobs.TryConsumeOutpostJobSlot(outpostGrid, Crew), Is.True);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(clientTicker.JobsAvailable[netOutpost][Crew], Is.EqualTo(2));
        });

        // A late joiner who picked the cove spawns on the pirate crew marker.
        var session = pair.Player;
        Assert.That(session, Is.Not.Null, "Connected pair must expose a player session.");
        HumanoidCharacterProfile profile = default!;
        await server.WaitPost(() => profile = HumanoidCharacterProfile.Random());
        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var spawns = server.System<LateJoinSpawnSystem>();
            spawns.Set(session!.UserId, outpostGrid);
            var spawning = server.System<StationSpawningSystem>();
            var result = spawning.SpawnPlayerCharacterOnStation(station, Crew, profile, player: session);
            Assert.That(result, Is.Not.Null, "Pirate spawn at the cove returned no entity.");
            mob = result!.Value;
        });
        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(mob);
            Assert.Multiple(() =>
            {
                Assert.That(xform.GridUid, Is.EqualTo(outpostGrid), "Pirate must spawn on the cove grid.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(mob), Is.False,
                    "Pirate must not spawn in a cryo pod.");
                Assert.That((xformSys.GetWorldPosition(mob) - crewPosition).Length() < 0.01f, Is.True,
                    "Pirate must spawn on the pirate crew marker.");
            });
        });

        // Without a pending choice, pirate crew still spawns at the pirate outpost when the station has one.
        EntityUid autoMob = default;
        await server.WaitPost(() =>
        {
            var spawning = server.System<StationSpawningSystem>();
            var result = spawning.SpawnPlayerCharacterOnStation(station, Crew, profile);
            Assert.That(result, Is.Not.Null, "Automatic pirate spawn at the cove returned no entity.");
            autoMob = result!.Value;
        });
        await server.WaitAssertion(() =>
        {
            var xform = entMan.GetComponent<TransformComponent>(autoMob);
            Assert.Multiple(() =>
            {
                Assert.That(xform.GridUid, Is.EqualTo(outpostGrid),
                    "Pirate without an outpost choice must still spawn at the pirate outpost.");
                Assert.That(entMan.HasComponent<CryostorageContainedComponent>(autoMob), Is.False,
                    "Pirate spawning at the pirate outpost must not spawn in a cryo pod.");
                Assert.That((xformSys.GetWorldPosition(autoMob) - crewPosition).Length() < 0.01f, Is.True,
                    "Pirate must spawn on the pirate crew marker.");
            });
        });

        // Exhausting the crew pool keeps the job listed with zero slots.
        await server.WaitAssertion(() =>
        {
            Assert.That(stationJobs.TryConsumeOutpostJobSlot(outpostGrid, Crew), Is.True);
            Assert.That(stationJobs.TryConsumeOutpostJobSlot(outpostGrid, Crew), Is.True);
            Assert.That(stationJobs.TryConsumeOutpostJobSlot(outpostGrid, Crew), Is.False);
        });
        await pair.RunTicksSync(10);
        await pair.Client.WaitAssertion(() =>
        {
            Assert.That(clientTicker.JobsAvailable[netOutpost].TryGetValue(Crew, out var crewSlots), Is.True,
                "Exhausted outpost-only jobs must stay in the late-join list.");
            Assert.That(crewSlots, Is.EqualTo(0),
                "Exhausted outpost-only jobs must advertise zero slots.");
            Assert.That(clientTicker.JobsAvailable[netStation].ContainsKey(Crew), Is.False,
                "Exhausted outpost-only jobs must not stay on the station late-join list.");
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
