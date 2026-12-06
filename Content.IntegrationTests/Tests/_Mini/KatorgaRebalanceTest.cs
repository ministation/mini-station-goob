// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server._CorvaxGoob.Skills;
using Content.Server._Mini.Katorga.Components;
using Content.Server.Administration.Managers;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Shared._CorvaxGoob.Skills;
using Content.Shared._Mini.Katorga.Components;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared.Access.Components;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class KatorgaRebalanceTest
{
    [Test]
    public async Task StartingGearJobsAndOreRateAreSelfSufficient()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var proto = server.ResolveDependency<IPrototypeManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var gear = proto.Index<StartingGearPrototype>("KatorgaInmateGear");

        Assert.Multiple(() =>
        {
            Assert.That(gear.Inhand, Does.Contain((EntProtoId)"MiningDrill"));
            Assert.That(gear.Inhand, Does.Contain((EntProtoId)"KatorgaProtoKineticAccelerator"));
            Assert.That(gear.Inhand, Does.Not.Contain((EntProtoId)"Pickaxe"));
            Assert.That(cfg.GetCVar(MiniCCVars.KatorgaPointsToTime), Is.EqualTo(0.0025d));

            foreach (var jobId in new[] { "Prisoner", "KatorgaMiner", "KatorgaFreeman" })
            {
                var skills = proto.Index<JobPrototype>(jobId).Skills;
                Assert.That(skills, Does.Contain(Skills.Shooting), jobId);
                Assert.That(skills, Does.Contain(Skills.Butchering), jobId);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConfinedPlayerReceivesFactionSkills()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
            InLobby = true,
            Destructive = true,
        });

        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var banMan = server.ResolveDependency<IBanManager>();
        var adminMan = server.ResolveDependency<IAdminManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var ticker = entMan.System<GameTicker>();

        cfg.SetCVar(MiniCCVars.KatorgaEnabled, true);
        ticker.ToggleReadyAll(true);
        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(10);

        var player = playerMan.Sessions.Single();
        for (var i = 0; i < 100 && player.Status != SessionStatus.InGame; i++)
        {
            await pair.RunTicksSync(1);
            await Task.Delay(20);
        }

        Assert.That(player.AttachedEntity, Is.Not.Null);
        await server.WaitPost(() => adminMan.DeAdmin(player));
        await server.WaitPost(() =>
        {
            var info = new CreateServerBanInfo("Katorga skills regression test");
            info.AddUser(player.UserId, player.Name);
            info.WithMinutes(60);
            banMan.CreateServerBan(info);
        });

        for (var i = 0; i < 40; i++)
        {
            await pair.RunTicksSync(1);
            if (player.AttachedEntity is { } mob && entMan.HasComponent<KatorgaBoundComponent>(mob))
                break;

            await Task.Delay(50);
        }

        await server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            var mob = player.AttachedEntity!.Value;
            Assert.That(entMan.HasComponent<KatorgaBoundComponent>(mob), Is.True);

            var skills = entMan.System<SkillsSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(skills.HasSkill(mob, Skills.Shooting), Is.True);
                Assert.That(skills.HasSkill(mob, Skills.Butchering), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    [TestCase("/Maps/_Mini/katorga.yml", "KatorgaFactionMiners")]
    [TestCase("/Maps/_Mini/katorga_free.yml", "KatorgaFactionFreemen")]
    public async Task MapsContainResearchProductionAndSustainablePower(string mapPath, string factionId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var mapSystem = entMan.System<SharedMapSystem>();

        await server.WaitPost(() =>
        {
            mapSystem.CreateMap(out var mapId);
            Assert.That(mapLoader.TryLoadGrid(
                mapId,
                new ResPath(mapPath),
                out var grid,
                DeserializationOptions.Default), Is.True);

            var gridUid = grid!.Value.Owner;
            var entities = entMan.EntityQueryEnumerator<TransformComponent, MetaDataComponent>();
            var prototypes = new List<string>();
            var generators = 0;
            var researchConsoles = 0;

            while (entities.MoveNext(out var uid, out var xform, out var meta))
            {
                if (xform.GridUid != gridUid || meta.EntityPrototype == null)
                    continue;

                var id = meta.EntityPrototype.ID;
                prototypes.Add(id);

                if (id == "KatorgaGeneratorRTG")
                {
                    generators++;
                    Assert.That(entMan.GetComponent<PowerSupplierComponent>(uid).MaxSupply,
                        Is.EqualTo(50000f));
                }

                if (id == "ComputerResearchAndDevelopment")
                {
                    researchConsoles++;
                    Assert.That(entMan.HasComponent<AccessReaderComponent>(uid), Is.False,
                        "Prisoners must be able to use the camp research console");
                }
            }

            Assert.Multiple(() =>
            {
                Assert.That(prototypes, Does.Contain("KatorgaOreProcessor"));
                Assert.That(prototypes, Does.Contain("CargoTechFab"));
                Assert.That(prototypes, Does.Contain("EngineeringTechFab"));
                Assert.That(prototypes, Does.Contain("ResearchAndDevelopmentServer"));
                Assert.That(researchConsoles, Is.EqualTo(1));
                Assert.That(generators, Is.EqualTo(3));
            });

            var spawns = entMan.EntityQuery<KatorgaSpawnPointComponent>()
                .Where(spawn => entMan.GetComponent<TransformComponent>(spawn.Owner).GridUid == gridUid &&
                                spawn.Faction?.Id == factionId);
            Assert.That(spawns, Is.Not.Empty);
            mapSystem.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }
}
