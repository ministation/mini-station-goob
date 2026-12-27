// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._CorvaxGoob.StationGoal;
using Content.Server._Mini.Typan.StationGoal;
using Content.Server._Mini.TypanWar;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Station.Systems;
using Content.Shared._Mini.Typan;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class StationGoalTest
{
    [Test]
    public async Task GoalItemsSpawnOnceAtTheStationFax()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var paper = server.System<StationGoalPaperSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();

        EntityUid station = default;
        EntityUid stationGrid = default;
        EntityUid centcomGrid = default;

        await server.WaitPost(() =>
        {
            stationGrid = map.Grid.Owner;
            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stations.AddGridToStation(station, stationGrid);

            // Two station faxes plus Central Command's receive-all fax cover both duplication paths.
            entMan.SpawnEntity("FaxMachineCaptain", new EntityCoordinates(stationGrid, 0.5f, 0.5f));
            entMan.SpawnEntity("FaxMachineCaptain", new EntityCoordinates(stationGrid, 1.5f, 0.5f));

            centcomGrid = maps.CreateGridEntity(map.MapId).Owner;
            entMan.SpawnEntity("FaxMachineCentcom", new EntityCoordinates(centcomGrid, 0.5f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
            var goal = prototypes.Index<StationGoalPrototype>("VirusologyAmbusol");
            Assert.That(paper.SendStationGoal(station, goal), Is.True, "the goal must reach the receiving faxes");

            var pills = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out var uid, out var meta))
            {
                if (meta.EntityPrototype?.ID == "PillRomerol")
                    pills.Add(uid);
            }

            Assert.That(pills, Has.Count.EqualTo(goal.Spawns.Count),
                "goal items must spawn once for the station, not once per receiving fax");
            Assert.That(pills.All(uid => entMan.GetComponent<TransformComponent>(uid).GridUid == stationGrid), Is.True,
                "goal items must appear at the station fax, never at Central Command");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TypanGoalsAssignObjectivesOnlyToTypanCrew()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var stations = server.System<StationSystem>();
        var minds = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var typanGoals = server.System<TypanStationGoalObjectiveSystem>();
        var ntGoals = server.System<NtStationGoalObjectiveSystem>();

        EntityUid typanStation = default;
        EntityUid centcomm = default;
        EntityUid typanMobUid = default;
        EntityUid ccMobUid = default;
        Entity<MindComponent> typanMind = default;
        Entity<MindComponent> centcommMind = default;
        var goal = prototypes.Index<StationGoalPrototype>("TypanGhostLogistics");

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            typanStation = entMan.SpawnEntity("StandardTypanStation", MapCoordinates.Nullspace);
            stations.AddGridToStation(typanStation, grid);

            var typanMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            typanMobUid = typanMob;
            typanMind = minds.CreateMind(null);
            minds.TransferTo(typanMind.Owner, typanMob, mind: typanMind);
            roles.MindAddJobRole(typanMind.Owner, jobPrototype: "TypanPatrol");

            // CentComm also carries TTStationHandleJob, but it is not a Typan station.
            centcomm = entMan.SpawnEntity("NanotrasenCentralCommand", MapCoordinates.Nullspace);
            var maps = server.System<SharedMapSystem>();
            var ccGridEntity = maps.CreateGridEntity(map.MapId);
            maps.SetTile(ccGridEntity, Vector2i.Zero, map.Tile.Tile);
            var ccGrid = ccGridEntity.Owner;
            server.System<SharedTransformSystem>().SetWorldPosition(ccGrid, new Vector2(50f, 0f));
            stations.AddGridToStation(centcomm, ccGrid);
            var ccMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(ccGrid, 0.5f, 0.5f));
            ccMobUid = ccMob;
            centcommMind = minds.CreateMind(null);
            minds.TransferTo(centcommMind.Owner, ccMob, mind: centcommMind);
            roles.MindAddJobRole(centcommMind.Owner, jobPrototype: "CentralCommandOfficial");

            typanGoals.OnStationGoalSent(typanStation, goal);
            typanGoals.OnStationGoalSent(centcomm, goal);
            ntGoals.OnStationGoalSent(typanStation, goal);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<TypanStationComponent>(centcomm), Is.False,
                    "NanotrasenCentralCommand must not be a Typan station");
                Assert.That(typanMind.Owner, Is.Not.EqualTo(centcommMind.Owner));
                Assert.That(stations.GetOwningStation(typanMobUid), Is.EqualTo(typanStation));
                Assert.That(stations.GetOwningStation(ccMobUid), Is.EqualTo(centcomm));
            });
            Assert.That(typanGoals.TryGetActiveGoalTitle(typanStation, out var typanTitle), Is.True);
            Assert.That(typanTitle, Is.EqualTo(Loc.GetString("station-goal-typan-ghost-logistics-card-title")));

            EntityUid? typanObjective = null;
            foreach (var objective in typanMind.Comp.Objectives)
            {
                if (entMan.HasComponent<TypanStationGoalObjectiveComponent>(objective))
                    typanObjective = objective;
            }
            Assert.That(typanObjective, Is.Not.Null, "Typan crew must receive the station goal objective");
            Assert.That(entMan.GetComponent<MetaDataComponent>(typanObjective!.Value).EntityName,
                Is.EqualTo(Loc.GetString("station-goal-typan-ghost-logistics-card-title")));

            Assert.That(typanGoals.TryGetActiveGoalTitle(centcomm, out _), Is.False,
                "CentComm must not be treated as a Typan station");
            Assert.That(centcommMind.Comp.Objectives.Any(o => entMan.HasComponent<TypanStationGoalObjectiveComponent>(o)),
                Is.False, "CentComm staff must not receive Typan station goal objectives");
            Assert.That(ntGoals.TryGetActiveGoalTitle(typanStation, out _), Is.False,
                "Typan goals must not be tracked as NT station goals");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NtGoalObjectiveUsesNtIssuerAndWording()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var stations = server.System<StationSystem>();
        var minds = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var ntGoals = server.System<NtStationGoalObjectiveSystem>();

        EntityUid station = default;
        Entity<MindComponent> captainMind = default;
        var goal = prototypes.Index<StationGoalPrototype>("Singularity");

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stations.AddGridToStation(station, grid);

            var captain = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            captainMind = minds.CreateMind(null);
            minds.TransferTo(captainMind.Owner, captain, mind: captainMind);
            roles.MindAddJobRole(captainMind.Owner, jobPrototype: "Captain");

            ntGoals.OnStationGoalSent(station, goal);
            ntGoals.TryAssignActiveGoalToMind(captainMind.Owner, captainMind.Comp, station);
        });

        await server.WaitAssertion(() =>
        {
            var objective = captainMind.Comp.Objectives.Single(o => entMan.HasComponent<NtStationGoalObjectiveComponent>(o));
            var meta = entMan.GetComponent<MetaDataComponent>(objective);
            var objectiveComp = entMan.GetComponent<ObjectiveComponent>(objective);

            Assert.That(meta.EntityName, Is.EqualTo(Loc.GetString("typan-station-goal-objective-default-title")));
            Assert.That(meta.EntityDescription, Does.Not.Contain("Тайпан").And.Not.Contain("Typan"),
                "NT station goal card must not refer to Typan command");
            Assert.That(objectiveComp.LocIssuer, Is.EqualTo(Loc.GetString("nt-station-goal-objective-issuer")));
            Assert.That(objectiveComp.LocIssuer, Does.Not.Contain("Тайпан").And.Not.Contain("Typan"),
                "NT station goal objective must use the Nanotrasen issuer");
        });

        await pair.CleanReturnAsync();
    }
}
