// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.CCVar;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles;
using NUnit.Framework;
using Robust.Server.Player;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class InternGhostRoleWhitelistTest
{
    private static readonly string[] InternGhostRoles = ["InternCoin", "NerdInternCoin", "RadioLeadIntern"];
    private const string WhitelistedJob = "CentralCommandAssistant";

    [Test]
    public async Task InternGhostRolesUseWhitelistedJob()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            Assert.That(prototypes.Index<JobPrototype>(WhitelistedJob).Whitelisted, Is.True);

            foreach (var id in InternGhostRoles)
            {
                var ghostRole = (GhostRoleComponent) prototypes.Index<EntityPrototype>(id).Components["GhostRole"].Component;
                Assert.That(ghostRole.JobProto, Is.EqualTo(new ProtoId<JobPrototype>(WhitelistedJob)), id);
                Assert.That(prototypes.Index<JobPrototype>(ghostRole.JobProto!.Value).Whitelisted, Is.True, id);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InternGhostRoleRequiresWhitelist()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var mapData = await pair.CreateTestMap();

        var entMan = server.ResolveDependency<IEntityManager>();
        var sPlayerMan = server.ResolveDependency<IPlayerManager>();
        var mindSystem = entMan.System<SharedMindSystem>();
        var conHost = client.ResolveDependency<IConsoleHost>();
        var session = sPlayerMan.Sessions.Single();
        var ghostRoleSystem = entMan.EntitySysManager.GetEntitySystem<GhostRoleSystem>();

        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, true);

        // The ghost command needs a body and a mind to leave behind.
        var originalMindId = session.ContentData()!.Mind!.Value;
        await server.WaitPost(() =>
        {
            var body = entMan.SpawnEntity("MobHuman", mapData.GridCoords);
            mindSystem.TransferTo(originalMindId, body, true);
        });
        await pair.RunTicksSync(10);

        conHost.ExecuteCommand("ghost");
        await pair.RunTicksSync(10);
        var ghost = session.AttachedEntity;
        Assert.That(ghost, Is.Not.Null);
        Assert.That(entMan.HasComponent<GhostComponent>(ghost!.Value), Is.True);

        EntityUid coin = default;
        await server.WaitPost(() => coin = entMan.SpawnEntity("InternCoin", mapData.GridCoords));
        await pair.RunTicksSync(10);

        GhostRoleComponent? role = null;
        await server.WaitPost(() =>
        {
            role = entMan.GetComponent<GhostRoleComponent>(coin);
            ghostRoleSystem.Request(session, role.Identifier);
        });
        await pair.RunTicksSync(10);

        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(ghost), "Non-whitelisted player must not take the intern ghost role");
            Assert.That(entMan.HasComponent<GhostComponent>(ghost!.Value), Is.True);
            Assert.That(role!.Taken, Is.False);
        });

        // Disabling the whitelist lets the same request through, proving the request itself works.
        server.CfgMan.SetCVar(CCVars.GameRoleWhitelist, false);
        await server.WaitPost(() => ghostRoleSystem.Request(session, role!.Identifier));
        await pair.RunTicksSync(10);

        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.Not.Null);
            Assert.That(session.AttachedEntity, Is.Not.EqualTo(ghost));
            Assert.That(entMan.HasComponent<GhostComponent>(session.AttachedEntity!.Value), Is.False);
        });

        await pair.CleanReturnAsync();
    }
}
