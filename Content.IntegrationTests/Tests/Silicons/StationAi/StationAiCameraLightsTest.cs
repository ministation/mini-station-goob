// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Silicons.StationAi;

/// <summary>
/// An AI projected from a holopad uses <c>StationAiHoloLocal</c>, which has no physics body or fixtures.
/// Toggling the camera lights action on it used to add <see cref="LightOnCollideColliderComponent"/> and
/// <see cref="FixturesChangeComponent"/> anyway; toggling it off then removed them and logged
/// "resolve: Can't resolve \"Robust.Shared.Physics.FixturesComponent\"" and an exception during immediate
/// component removal.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedStationAiSystem))]
public sealed class StationAiCameraLightsTest
{
    private sealed class ErrorLogCapture : ILogHandler
    {
        public readonly List<string> Messages = [];

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (Messages)
                Messages.Add(message.RenderMessage());
        }

        public string[] Snapshot()
        {
            lock (Messages)
                return Messages.ToArray();
        }
    }

    private static EntityUid FindCameraLightsAction(IEntityManager entMan, SharedActionsSystem actions, EntityUid performer)
    {
        foreach (var action in actions.GetActions(performer))
        {
            if (entMan.TryGetComponent<InstantActionComponent>(action.Owner, out var instant) &&
                instant.Event is RelayedActionComponentChangeEvent)
            {
                return action.Owner;
            }
        }

        Assert.Fail("The held AI must have the camera lights action");
        return default;
    }

    private static EntityUid SpawnAiWithBrain(IEntityManager entMan, SharedContainerSystem containers, EntityUid core, EntityUid brain)
    {
        Assert.That(containers.TryGetContainer(core, StationAiCoreComponent.Container, out var container), Is.True,
            "the AI core must have a mind container");
        Assert.That(containers.Insert(brain, container!), Is.True,
            "the AI brain must be insertable into the core");

        Assert.That(entMan.HasComponent<StationAiHeldComponent>(brain), Is.True,
            "the inserted AI must hold the AI action set");
        Assert.That(entMan.TryGetComponent<StationAiCoreComponent>(core, out var coreComp), Is.True);

        return coreComp!.RemoteEntity!.Value;
    }

    [Test]
    public async Task FixturelessEntityColliderRemovalDoesNotResolveMissingFixtures()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        try
        {
            await server.WaitPost(() =>
            {
                var holo = entMan.SpawnEntity("StationAiHoloLocal", map.GridCoords);
                Assert.That(entMan.HasComponent<FixturesComponent>(holo), Is.False,
                    "StationAiHoloLocal must not have physics fixtures");

                entMan.AddComponent<LightOnCollideColliderComponent>(holo);
                Assert.That(entMan.RemoveComponent<LightOnCollideColliderComponent>(holo), Is.True,
                    "the test collider must be removed");
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var messages = errors.Snapshot();
                Assert.That(messages, Is.Empty,
                    $"removing LightOnCollideCollider from a fixtureless entity must not log errors: {string.Join('\n', messages)}");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LocalHoloCameraLightsToggleDoesNotResolveMissingFixtures()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid holo = default;
        EntityUid action = default;
        EntityUid brain = default;
        var addedCollider = false;
        var addedFixturesChange = false;

        try
        {
            await server.WaitPost(() =>
            {
                var containers = server.System<SharedContainerSystem>();
                var aiSystem = server.System<Content.Server.Silicons.StationAi.StationAiSystem>();
                var actions = server.System<SharedActionsSystem>();

                var core = entMan.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
                brain = entMan.SpawnEntity("StationAiBrain", map.GridCoords);

                SpawnAiWithBrain(entMan, containers, core, brain);

                // Switch to the physical hologram projected from a holopad.
                var coreComp = entMan.GetComponent<StationAiCoreComponent>(core);
                aiSystem.SwitchRemoteEntityMode(new Entity<StationAiCoreComponent?>(core, coreComp), false);
                holo = coreComp.RemoteEntity!.Value;

                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<FixturesComponent>(holo), Is.False,
                        "StationAiHoloLocal must not have physics fixtures");
                    Assert.That(entMan.HasComponent<PhysicsComponent>(holo), Is.False,
                        "StationAiHoloLocal must not have a physics body");
                });

                action = FindCameraLightsAction(entMan, actions, brain);

                // First use tries to add the camera light components to the fixtureless hologram.
                Assert.That(actions.TryPerformAction(brain, new RequestPerformActionEvent(entMan.GetNetEntity(action))), Is.True,
                    "the camera lights action must run");
                addedCollider = entMan.HasComponent<LightOnCollideColliderComponent>(holo);
                addedFixturesChange = entMan.HasComponent<FixturesChangeComponent>(holo);

                // Second use removes them; this is where the production log errored.
                Assert.That(actions.TryPerformAction(brain, new RequestPerformActionEvent(entMan.GetNetEntity(action))), Is.True,
                    "the camera lights action must run again");
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var messages = errors.Snapshot();
                Assert.That(messages, Is.Empty,
                    $"toggling camera lights on a holopad-projected AI must not log errors: {string.Join('\n', messages)}");
                Assert.Multiple(() =>
                {
                    Assert.That(addedCollider, Is.False,
                        "camera light components must not be added to a hologram without fixtures");
                    Assert.That(addedFixturesChange, Is.False,
                        "fixture changes must not be added to a hologram without fixtures");
                    Assert.That(entMan.HasComponent<LightOnCollideColliderComponent>(holo), Is.False);
                    Assert.That(entMan.HasComponent<FixturesChangeComponent>(holo), Is.False);
                });
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RemoteEyeCameraLightsStillToggle()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid eye = default;
        EntityUid action = default;
        EntityUid brain = default;

        try
        {
            await server.WaitPost(() =>
            {
                var containers = server.System<SharedContainerSystem>();
                var actions = server.System<SharedActionsSystem>();

                var core = entMan.SpawnEntity("PlayerStationAiEmpty", map.GridCoords);
                brain = entMan.SpawnEntity("StationAiBrain", map.GridCoords);

                eye = SpawnAiWithBrain(entMan, containers, core, brain);
                Assert.That(entMan.HasComponent<FixturesComponent>(eye), Is.True,
                    "the remote AI eye must have physics fixtures");

                action = FindCameraLightsAction(entMan, actions, brain);
                var actionComp = entMan.GetComponent<ActionComponent>(action);

                Assert.That(actions.TryPerformAction(brain, new RequestPerformActionEvent(entMan.GetNetEntity(action))), Is.True,
                    "the camera lights action must run");

                Assert.Multiple(() =>
                {
                    Assert.That(actionComp.Toggled, Is.True, "the camera lights action must toggle on");
                    Assert.That(entMan.HasComponent<LightOnCollideColliderComponent>(eye), Is.True,
                        "the remote AI eye must get the camera light collider");
                    Assert.That(entMan.HasComponent<FixturesChangeComponent>(eye), Is.True,
                        "the remote AI eye must get the camera light fixture");
                    Assert.That(entMan.GetComponent<FixturesComponent>(eye).Fixtures.ContainsKey("lightTrigger"), Is.True,
                        "the remote AI eye must get the light trigger fixture");
                });

                Assert.That(actions.TryPerformAction(brain, new RequestPerformActionEvent(entMan.GetNetEntity(action))), Is.True,
                    "the camera lights action must run again");

                Assert.Multiple(() =>
                {
                    Assert.That(actionComp.Toggled, Is.False, "the camera lights action must toggle off");
                    Assert.That(entMan.HasComponent<LightOnCollideColliderComponent>(eye), Is.False);
                    Assert.That(entMan.HasComponent<FixturesChangeComponent>(eye), Is.False);
                    Assert.That(entMan.GetComponent<FixturesComponent>(eye).Fixtures.ContainsKey("lightTrigger"), Is.False,
                        "the light trigger fixture must be removed");
                });
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var messages = errors.Snapshot();
                Assert.That(messages, Is.Empty,
                    $"toggling camera lights on the remote AI eye must not log errors: {string.Join('\n', messages)}");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
