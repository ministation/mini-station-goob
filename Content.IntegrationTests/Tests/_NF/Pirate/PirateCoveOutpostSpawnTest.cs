// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server._NF.Pirate.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.Tiles;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF.Pirate;

/// <summary>
/// Spawns the real pirate_cove GridSpawnGroup on a station and checks the outpost
/// wiring: components, late-join jobs, bounty database and placement distance.
/// </summary>
[TestFixture]
public sealed class PirateCoveOutpostSpawnTest
{
    private static readonly ProtoId<JobPrototype> Captain = "NFPirateCaptain";
    private static readonly ProtoId<JobPrototype> FirstMate = "NFPirateFirstMate";
    private static readonly ProtoId<JobPrototype> Crew = "NFPirate";

    [Test]
    public async Task PirateCoveSpawnsAsOutpostWithBountiesAndJobs()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var stationSys = server.System<StationSystem>();
        var stationJobs = server.System<StationJobsSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid cove = default;
        Vector2 stationCenter = default;
        Vector2 coveCenter = default;

        await server.WaitPost(() =>
        {
            var cfg = server.ResolveDependency<IConfigurationManager>();
            cfg.SetCVar(CCVars.EmergencyShuttleEnabled, false);
            cfg.SetCVar(CCVars.GridFill, true);

            for (var x = -20; x <= 20; x++)
            {
                for (var y = -20; y <= 20; y++)
                    mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            // Maps give NFPirate unlimited slots; the outpost borrows them instead of a JobCounts cap.
            stationJobs.MakeJobUnlimited(station, Crew);
            var data = entMan.GetComponent<StationDataComponent>(station);
            entMan.RemoveComponent<StationCargoShuttleComponent>(station);
            entMan.RemoveComponent<StationEmergencyShuttleComponent>(station);
            entMan.RemoveComponent<StationArrivalsComponent>(station);
            entMan.RemoveComponent<StationCentcommComponent>(station);

            // Only the pirate cove group; avoid loading cargo, trade, ruins and wrecks here.
            var spawn = entMan.GetComponent<GridSpawnComponent>(station);
#pragma warning disable RA0002
            foreach (var key in spawn.Groups.Keys.Where(k => k != "pirate_cove").ToList())
                spawn.Groups.Remove(key);
#pragma warning restore RA0002

            stationSys.AddGridToStation(station, map.Grid.Owner);
            var ev = new StationPostInitEvent((station, data));
            entMan.EventBus.RaiseLocalEvent(station, ref ev, true);

            stationCenter = xformSys.GetWorldMatrix(map.Grid.Owner).TransformBox(map.Grid.Comp.LocalAABB).Center;

            var query = entMan.EntityQueryEnumerator<PirateOutpostComponent, MapGridComponent>();
            Assert.That(query.MoveNext(out cove, out _, out var coveGrid), Is.True, "pirate_cove group must spawn a pirate outpost grid");
            coveCenter = xformSys.GetWorldMatrix(cove).TransformBox(coveGrid.LocalAABB).Center;
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<LateJoinOutpostComponent>(cove), Is.True, "Pirate Cove must be a late-join outpost");
                Assert.That(entMan.HasComponent<ProtectedGridComponent>(cove), Is.True, "Pirate Cove must be a protected grid");
                Assert.That(entMan.HasComponent<SectorPirateBountyDatabaseComponent>(cove), Is.True, "Pirate Cove must host the bounty database");
                Assert.That(entMan.HasComponent<SectorDeflectorComponent>(cove), Is.True, "Pirate Cove must have a sector deflector");
            });

            var lateJoin = entMan.GetComponent<LateJoinOutpostComponent>(cove);
            Assert.Multiple(() =>
            {
                Assert.That(lateJoin.Jobs, Is.EquivalentTo(new[] { Captain, FirstMate, Crew }),
                    "Pirate Cove must advertise the three pirate jobs");
                Assert.That(lateJoin.JobCounts[Captain], Is.EqualTo(1));
                Assert.That(lateJoin.JobCounts[FirstMate], Is.EqualTo(3));
                Assert.That(lateJoin.JobCounts.ContainsKey(Crew), Is.False,
                    "Regular pirates have no outpost cap and use the station's unlimited slots");
            });

            var shield = entMan.GetComponent<SectorDeflectorComponent>(cove);
            Assert.That(shield.Outpost, Is.True, "Pirate Cove shield must count as an outpost for sector zones");
            Assert.That(shield.Pirate, Is.True, "Pirate Cove shield must be marked as a pirate shield");

            var db = entMan.GetComponent<SectorPirateBountyDatabaseComponent>(cove);
            Assert.Multiple(() =>
            {
                Assert.That(db.MaxBounties, Is.GreaterThan(0));
                Assert.That(db.Bounties, Has.Count.EqualTo(db.MaxBounties),
                    "Pirate Cove must pre-fill its bounty board on map init");
                Assert.That(db.Bounties.All(b => b.Id.StartsWith("ARR-", System.StringComparison.Ordinal)), Is.True,
                    "Pre-filled bounties must carry generated ids");
            });

            var distance = Vector2.Distance(stationCenter, coveCenter);
            Assert.That(distance, Is.InRange(1199.5f, 1800.5f), "Pirate Cove must spawn 1200-1800 tiles from the station");

            var member = entMan.GetComponent<StationMemberComponent>(cove);
            Assert.That(member.Station, Is.EqualTo(station), "Pirate Cove must belong to the station");
        });

        await server.WaitAssertion(() =>
        {
            // Outpost-only jobs become real station jobs so they can be picked at round start.
            Assert.Multiple(() =>
            {
                Assert.That(stationJobs.TryGetJobSlot(station, Captain, out var captainSlots), Is.True);
                Assert.That(captainSlots, Is.EqualTo(1));
                Assert.That(stationJobs.TryGetJobSlot(station, FirstMate, out var firstMateSlots), Is.True);
                Assert.That(firstMateSlots, Is.EqualTo(3));
                Assert.That(stationJobs.TryGetJobSlot(station, Crew, out var crewSlots), Is.True);
                Assert.That(crewSlots, Is.Null, "Regular pirates must have unlimited station slots");
            });
        });

        await pair.CleanReturnAsync();
    }
}
