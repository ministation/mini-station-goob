// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server._CorvaxGoob.Skills;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._CorvaxGoob.Skills;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using SkillTypes = Content.Shared._CorvaxGoob.Skills.Skills;

namespace Content.IntegrationTests.Tests._CorvaxGoob.Skills;

/// <summary>
/// Shuttle control is universal: every mob, job and ghost role can pilot, while all
/// other skills keep their per-role grants and revocations.
/// </summary>
[TestFixture]
public sealed class PilotingSkillTest
{
    private const string NoSkillsMobProtoId = "PilotingNoSkillsMobTest";
    private const string ShootingMobProtoId = "PilotingShootingMobTest";
    private const string GhostRoleMobProtoId = "PilotingGhostRoleMobTest";
    private const string GhostRoleSpawnerProtoId = "PilotingGhostRoleSpawnerTest";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: PilotingNoSkillsMobTest
          components:
          - type: MobState
          - type: MobThresholds
            thresholds:
              0: Alive

        - type: entity
          id: PilotingShootingMobTest
          components:
          - type: MobState
          - type: MobThresholds
            thresholds:
              0: Alive
          - type: EntitySkills
            skills: [Shooting]

        - type: entity
          id: PilotingGhostRoleMobTest
          components:
          - type: MobState
          - type: MobThresholds
            thresholds:
              0: Alive
          - type: EntitySkills

        - type: entity
          id: PilotingGhostRoleSpawnerTest
          components:
          - type: GhostRole
            makeSentient: false
            skills:
            - Shooting
          - type: GhostRoleMobSpawner
            prototype: PilotingGhostRoleMobTest
        """;

    [Test]
    public async Task ArbitraryMobsAndJobsHaveShuttleControl()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var skills = server.System<SkillsSystem>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();

        EntityUid noSkills = default;
        EntityUid shooting = default;
        EntityUid mouse = default;
        EntityUid human = default;
        EntityUid wardenHelper = default;
        EntityUid pilot = default;
        EntityUid surgeon = default;
        EntityUid cargoTech = default;
        EntityUid allSkills = default;

        await server.WaitPost(() =>
        {
            noSkills = entMan.SpawnEntity(NoSkillsMobProtoId, map.GridCoords);
            shooting = entMan.SpawnEntity(ShootingMobProtoId, map.GridCoords);
            mouse = entMan.SpawnEntity("MobMouse", map.GridCoords);
            human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            wardenHelper = entMan.SpawnEntity("MobHuman", map.GridCoords);
            pilot = entMan.SpawnEntity("MobHuman", map.GridCoords);
            surgeon = entMan.SpawnEntity("MobHuman", map.GridCoords);
            cargoTech = entMan.SpawnEntity("MobHuman", map.GridCoords);
            allSkills = entMan.SpawnEntity("MobHuman", map.GridCoords);

            skills.GrantSkill(wardenHelper, protoMan.Index<JobPrototype>("WardenHelper").Skills, true);
            skills.GrantSkill(pilot, protoMan.Index<JobPrototype>("Pilot").Skills, true);
            skills.GrantSkill(surgeon, protoMan.Index<JobPrototype>("Surgeon").Skills, true);
            skills.GrantSkill(cargoTech, protoMan.Index<JobPrototype>("CargoTechnician").Skills, true);
            skills.GrantSkillOrDefault(allSkills, null, true);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            // Every entity can pilot, including entities without EntitySkillsComponent.
            foreach (var uid in new[]
                     {
                         noSkills, shooting, mouse, human, wardenHelper, pilot, surgeon, cargoTech, allSkills,
                     })
            {
                Assert.That(skills.HasSkill(uid, SkillTypes.ShuttleControl), Is.True,
                    $"entity {uid} must have shuttle control");
            }

            Assert.That(entMan.HasComponent<EntitySkillsComponent>(noSkills), Is.False);
            Assert.That(skills.HasSkill(noSkills, SkillTypes.Surgery), Is.False);
            Assert.That(skills.HasSkill(noSkills, SkillTypes.Shooting), Is.False);

            Assert.That(skills.TryGetSkills(shooting, out var shootingSkills), Is.True);
            Assert.That(shootingSkills, Does.Contain(SkillTypes.ShuttleControl));
            Assert.That(shootingSkills, Does.Contain(SkillTypes.Shooting));
            Assert.That(shootingSkills, Does.Not.Contain(SkillTypes.Surgery));
            Assert.That(skills.HasSkill(shooting, SkillTypes.Surgery), Is.False);

            // A real human without a job list keeps only universal shuttle control.
            Assert.That(skills.TryGetSkills(human, out var humanSkills), Is.True);
            Assert.That(humanSkills, Does.Contain(SkillTypes.ShuttleControl));
            Assert.That(skills.HasSkill(human, SkillTypes.Surgery), Is.False);
            Assert.That(skills.HasSkill(human, SkillTypes.Shooting), Is.False);
            Assert.That(skills.HasSkill(mouse, SkillTypes.Surgery), Is.False);

            // Job skill lists grant only their declared skills plus universal shuttle control.
            Assert.That(skills.TryGetSkills(wardenHelper, out var wardenSkills), Is.True);
            Assert.That(wardenSkills, Is.EquivalentTo(new[] { SkillTypes.ShuttleControl, SkillTypes.Shooting }));
            Assert.That(skills.HasSkill(wardenHelper, SkillTypes.Surgery), Is.False);

            Assert.That(skills.TryGetSkills(pilot, out var pilotSkills), Is.True);
            Assert.That(pilotSkills, Is.EquivalentTo(new[] { SkillTypes.ShuttleControl, SkillTypes.Shooting }));
            Assert.That(skills.HasSkill(pilot, SkillTypes.Surgery), Is.False);

            Assert.That(skills.TryGetSkills(surgeon, out var surgeonSkills), Is.True);
            Assert.That(surgeonSkills, Does.Contain(SkillTypes.Surgery));
            Assert.That(surgeonSkills, Does.Contain(SkillTypes.MedicalEquipment));
            Assert.That(surgeonSkills, Does.Contain(SkillTypes.Butchering));
            Assert.That(surgeonSkills, Does.Contain(SkillTypes.ShuttleControl));
            Assert.That(skills.HasSkill(surgeon, SkillTypes.Shooting), Is.False);

            Assert.That(skills.TryGetSkills(cargoTech, out var cargoSkills), Is.True);
            Assert.That(cargoSkills, Is.EquivalentTo(new[] { SkillTypes.ShuttleControl }));
            Assert.That(skills.HasSkill(cargoTech, SkillTypes.Surgery), Is.False);
            Assert.That(skills.HasSkill(cargoTech, SkillTypes.Shooting), Is.False);

            // Ghost-role-style default grants still mean all skills plus universal shuttle control.
            Assert.That(skills.TryGetSkills(allSkills, out var allGranted), Is.True);
            Assert.That(allGranted, Does.Contain(SkillTypes.All));
            Assert.That(allGranted, Does.Contain(SkillTypes.ShuttleControl));
            Assert.That(skills.HasSkill(allSkills, SkillTypes.Surgery), Is.True);

            // Revoking other skills still works; shuttle control stays universal.
            skills.RevokeSkill(surgeon, SkillTypes.Surgery);
            Assert.That(skills.HasSkill(surgeon, SkillTypes.Surgery), Is.False);
            Assert.That(skills.HasSkill(surgeon, SkillTypes.MedicalEquipment), Is.True);
            Assert.That(skills.HasSkill(surgeon, SkillTypes.ShuttleControl), Is.True);

            skills.RevokeSkill(allSkills, SkillTypes.All);
            Assert.That(skills.TryGetSkills(allSkills, out var afterRevoke), Is.True);
            Assert.That(afterRevoke, Is.EquivalentTo(new[] { SkillTypes.ShuttleControl }));
            Assert.That(skills.HasSkill(allSkills, SkillTypes.Surgery), Is.False);
            Assert.That(skills.HasSkill(allSkills, SkillTypes.Shooting), Is.False);

            skills.RevokeSkill(allSkills, SkillTypes.ShuttleControl);
            Assert.That(skills.HasSkill(allSkills, SkillTypes.ShuttleControl), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SpawnedGhostRoleHasShuttleControl()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            Dirty = true,
        });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var skills = server.System<SkillsSystem>();
        var mapData = await pair.CreateTestMap();
        var session = playerMan.Sessions.Single();

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            var spawner = entMan.SpawnEntity(GhostRoleSpawnerProtoId, mapData.GridCoords);
            var ev = new TakeGhostRoleEvent(session);
            entMan.EventBus.RaiseLocalEvent(spawner, ref ev);

            Assert.That(ev.TookRole, Is.True, "the ghost role should be taken");
            Assert.That(session.AttachedEntity, Is.Not.Null, "the player should control the spawned mob");
            mob = session.AttachedEntity!.Value;
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(skills.HasSkill(mob, SkillTypes.ShuttleControl), Is.True,
                "the spawned ghost role must have shuttle control");
            Assert.That(skills.HasSkill(mob, SkillTypes.Shooting), Is.True,
                "the ghost role's declared Shooting skill must be granted");
            Assert.That(skills.HasSkill(mob, SkillTypes.Surgery), Is.False,
                "the ghost role must not get undeclared skills");
            Assert.That(skills.TryGetSkills(mob, out var roleSkills), Is.True);
            Assert.That(roleSkills, Is.EquivalentTo(new[] { SkillTypes.ShuttleControl, SkillTypes.Shooting }));
        });

        await pair.CleanReturnAsync();
    }
}

