// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared.Ghost.Roles;
using Content.Shared.Ghost.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Ghost;

/// <summary>
/// The ghost role radio message carries a prototype id chosen by the client. The server must
/// only accept ids from the spawner's selectable list and must not resolve (and log an error for)
/// other ids, such as the "BlueShieldDeputy" entity prototype seen in the production log.
/// </summary>
[TestFixture]
[TestOf(typeof(GhostRoleSystem))]
public sealed class GhostRoleRadioValidationTest
{
    private const string SpawnerProtoId = "GhostRoleRadioValidationSpawner";
    private const string InitialMobProtoId = "GhostRoleRadioValidationInitialMob";
    private const string SelectableMobProtoId = "GhostRoleRadioValidationSelectableMob";
    private const string UnselectableMobProtoId = "GhostRoleRadioValidationUnselectableMob";
    private const string SelectableRoleProtoId = "GhostRoleRadioValidationSelectableRole";
    private const string UnselectableRoleProtoId = "GhostRoleRadioValidationUnselectableRole";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          id: {SpawnerProtoId}
          components:
          - type: GhostRole
          - type: GhostRoleMobSpawner
            prototype: {InitialMobProtoId}
            selectablePrototypes:
            - {SelectableRoleProtoId}

        - type: entity
          id: {InitialMobProtoId}
          components:
          - type: MobState

        - type: entity
          id: {SelectableMobProtoId}
          components:
          - type: MobState

        - type: entity
          id: {UnselectableMobProtoId}
          components:
          - type: MobState

        - type: ghostRole
          id: {SelectableRoleProtoId}
          name: ghost-role-information-bsd-name
          description: ghost-role-information-bsd-description
          rules: ghost-role-information-bsd-rules
          entityPrototype: {SelectableMobProtoId}

        - type: ghostRole
          id: {UnselectableRoleProtoId}
          name: ghost-role-information-bsd-name
          description: ghost-role-information-bsd-description
          rules: ghost-role-information-bsd-rules
          entityPrototype: {UnselectableMobProtoId}
        """;

    private sealed class ErrorLogCapture : ILogHandler
    {
        private readonly List<string> _messages = new();

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (_messages)
                _messages.Add(message.RenderMessage());
        }

        public void Clear()
        {
            lock (_messages)
                _messages.Clear();
        }

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }

    [Test]
    public async Task NonSelectableRadioIdsAreIgnoredWithoutResolveError()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        try
        {
            EntityUid spawner = default;
            await server.WaitPost(() => spawner = entMan.SpawnEntity(SpawnerProtoId, map.GridCoords));

            await server.WaitAssertion(() =>
            {
                var spawnerComponent = entMan.GetComponent<GhostRoleMobSpawnerComponent>(spawner);
                Assert.Multiple(() =>
                {
                    Assert.That(spawnerComponent.Prototype?.Id, Is.EqualTo(InitialMobProtoId),
                        "the test spawner must start with its configured prototype");
                    Assert.That(spawnerComponent.SelectablePrototypes.Contains(SelectableRoleProtoId), Is.True,
                        "the test spawner must list the selectable ghost role prototype");
                });

                errors.Clear();
            });

            await server.WaitPost(() =>
            {
                // An entity prototype id is not a GhostRolePrototype, so resolving it used to log an error.
                var invalid = new GhostRoleRadioMessage("BlueShieldDeputy");
                entMan.EventBus.RaiseLocalEvent(spawner, (object) invalid, true);

                // A valid ghost role that is not in this spawner's selectable list must not switch the mode either.
                var unselectable = new GhostRoleRadioMessage(UnselectableRoleProtoId);
                entMan.EventBus.RaiseLocalEvent(spawner, (object) unselectable, true);
            });

            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                var spawnerComponent = entMan.GetComponent<GhostRoleMobSpawnerComponent>(spawner);
                var protoErrors = errors.Snapshot()
                    .Where(message => message.Contains("GhostRolePrototype") || message.Contains("BlueShieldDeputy"))
                    .ToArray();

                Assert.Multiple(() =>
                {
                    Assert.That(protoErrors, Is.Empty,
                        $"unselectable radio ids must not be resolved or logged: {string.Join('\n', protoErrors)}");
                    Assert.That(spawnerComponent.Prototype?.Id, Is.EqualTo(InitialMobProtoId),
                        "an unselectable radio choice must not change the ghost role spawner");
                });

                errors.Clear();
            });

            await server.WaitPost(() =>
            {
                var selectable = new GhostRoleRadioMessage(SelectableRoleProtoId);
                entMan.EventBus.RaiseLocalEvent(spawner, (object) selectable, true);
            });

            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                var spawnerComponent = entMan.GetComponent<GhostRoleMobSpawnerComponent>(spawner);
                var protoErrors = errors.Snapshot()
                    .Where(message => message.Contains("GhostRolePrototype") || message.Contains("BlueShieldDeputy"))
                    .ToArray();

                Assert.Multiple(() =>
                {
                    Assert.That(spawnerComponent.Prototype?.Id, Is.EqualTo(SelectableMobProtoId),
                        "a selectable choice must still switch the ghost role spawner");
                    Assert.That(entMan.HasComponent<GhostRoleComponent>(spawner), Is.True,
                        "switching a spawner must ensure the ghost role component exists");
                    Assert.That(protoErrors, Is.Empty,
                        $"a valid selectable radio choice must not log prototype errors: {string.Join('\n', protoErrors)}");
                });
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
