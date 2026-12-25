// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server._CorvaxGoob.Skills;
using Content.Shared._CorvaxGoob.Skills;
using Content.Shared.Silicons.Borgs;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Every borg chassis must carry all skills regardless of how a player gets into it
/// (job spawn, ghost role, positronic brain, AI remote control).
/// </summary>
[TestFixture]
public sealed class BorgSkillsTest
{
    private static readonly string[] BorgPrototypes =
    {
        "BorgChassisSelectable",
        "PlayerBorgBattery",
        "BorgChassisSecurity",
        "BorgChassisSyndicateAssault",
        "PlayerBorgSyndicateAssaultBattery",
        "BorgChassisDerelict",
        "PlayerBorgTypanBattery",
        "PlayerBorgTypanSecurity",
        "BorgChassisSEC",
        "PlayerBorgUrist",
        "XenoborgEngi",
        "MobRatvarCyborg",
    };

    [Test]
    public async Task AllBorgChassisHaveAllSkills()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var skills = server.System<SkillsSystem>();
        var spawned = new List<(string Id, EntityUid Uid)>();

        await server.WaitPost(() =>
        {
            foreach (var id in BorgPrototypes)
                spawned.Add((id, entMan.SpawnEntity(id, map.GridCoords)));
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            foreach (var (id, uid) in spawned)
            {
                Assert.That(entMan.TryGetComponent<EntitySkillsComponent>(uid, out var comp), Is.True, $"{id} has no skills component");
                Assert.That(comp!.Skills, Does.Contain(Skills.All), $"{id} must have all skills");
                Assert.That(skills.HasSkill(uid, Skills.Surgery), Is.True, $"{id} must pass skill checks");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BorgsKeepAllSkillsAfterGrantsAndRevokes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var skills = server.System<SkillsSystem>();
        EntityUid borg = default;

        await server.WaitPost(() =>
        {
            borg = entMan.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            skills.GrantSkill(borg, new HashSet<Skills> { Skills.Shooting }, clearSkills: true);
            skills.RevokeSkill(borg, Skills.All);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<EntitySkillsComponent>(borg, out var comp), Is.True);
            Assert.That(comp!.Skills, Does.Contain(Skills.All), "borgs must keep all skills after grant/revoke");
            Assert.That(skills.HasSkill(borg, Skills.Surgery), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BugborgSkinsStayRemoved()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            Assert.That(server.ProtoMan.HasIndex<EntityPrototype>("BorgChassisGenericBugborg"), Is.False);
            Assert.That(
                server.ProtoMan.EnumeratePrototypes<BorgSubtypePrototype>().Any(s => s.SpritePath.ToString().Contains("_Omu/Mobs/Silicon")),
                Is.False,
                "Omu bugborg skins must not come back");
        });

        await pair.CleanReturnAsync();
    }
}
