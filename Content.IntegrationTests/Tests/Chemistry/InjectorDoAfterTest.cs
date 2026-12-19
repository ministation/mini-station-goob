// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Chemistry;

/// <summary>
/// A mob without a <see cref="DoAfterComponent"/> (e.g. a holo clown guardian) has hands and can hold an
/// injector, so injecting/drawing used to pass it to <see cref="SharedDoAfterSystem.TryStartDoAfter"/> as
/// the user, which logged "Attempting to start a doAfter with invalid user".
/// </summary>
[TestFixture]
[TestOf(typeof(InjectorSystem))]
public sealed class InjectorDoAfterTest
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

        public void Clear()
        {
            lock (Messages)
                Messages.Clear();
        }

        public string[] Snapshot()
        {
            lock (Messages)
                return Messages.ToArray();
        }
    }

    [Test]
    public async Task GuardianWithInjectorDoesNotStartInjectorDoAfter()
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
            await server.WaitPost(() =>
            {
                var user = entMan.SpawnEntity("MobHoloClownGuardian", map.GridCoords);
                var syringe = entMan.SpawnEntity("Syringe", map.GridCoords);
                var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
                var mobTarget = entMan.SpawnEntity("MobHuman", map.GridCoords);

                var hands = entMan.System<SharedHandsSystem>();
                var solutions = entMan.System<SharedSolutionContainerSystem>();
                Assert.That(solutions.TryGetSolution(beaker, "beaker", out var beakerSolutionEnt, out var beakerSolution), Is.True,
                    "the test beaker must have a beaker solution");
                Assert.That(solutions.TryAddReagent(beakerSolutionEnt.Value, "Water", 50, out _), Is.True,
                    "the test beaker must contain a drawable solution");
                Assert.That(solutions.TryGetSolution(syringe, "injector", out _, out var syringeSolution), Is.True,
                    "the test injector must have an injector solution");

                var pickedUp = hands.TryPickupAnyHand(user, syringe);
                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<DoAfterComponent>(user), Is.False,
                        "the holo clown guardian must not have a DoAfterComponent");
                    Assert.That(entMan.HasComponent<InjectorComponent>(syringe), Is.True,
                        "the test item must be an injector");
                    Assert.That(pickedUp, Is.True,
                        "the holo clown guardian must be able to hold the injector");
                });

                var beakerVolume = beakerSolution.Volume;
                var syringeVolume = syringeSolution.Volume;

                errors.Clear();

                // Draw from a container, the path from the production log.
                var containerEv = new AfterInteractEvent(user, syringe, beaker,
                    entMan.GetComponent<TransformComponent>(beaker).Coordinates, true);
                entMan.EventBus.RaiseLocalEvent(syringe, containerEv);

                // Use the injector on a mob.
                var mobEv = new AfterInteractEvent(user, syringe, mobTarget,
                    entMan.GetComponent<TransformComponent>(mobTarget).Coordinates, true);
                entMan.EventBus.RaiseLocalEvent(syringe, mobEv);

                Assert.That(errors.Snapshot(), Is.Empty,
                    "injector interactions as a user without DoAfterComponent must not start a do-after or log an error");
                Assert.That(beakerSolution.Volume, Is.EqualTo(beakerVolume),
                    "a rejected draw must not change the container");
                Assert.That(syringeSolution.Volume, Is.EqualTo(syringeVolume),
                    "a rejected draw must not fill the injector");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UserWithInjectorStartsInjectorDoAfter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var syringe = entMan.SpawnEntity("Syringe", map.GridCoords);
            var beaker = entMan.SpawnEntity("Beaker", map.GridCoords);
            var mobTarget = entMan.SpawnEntity("MobHuman", map.GridCoords);

            var hands = entMan.System<SharedHandsSystem>();
            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var beakerSolutionEnt, out var beakerSolution), Is.True,
                "the test beaker must have a beaker solution");
            Assert.That(solutions.TryAddReagent(beakerSolutionEnt.Value, "Water", 50, out _), Is.True,
                "the test beaker must contain a drawable solution");
            Assert.That(solutions.TryGetSolution(syringe, "injector", out _, out var syringeSolution), Is.True,
                "the test injector must have an injector solution");

            var pickedUp = hands.TryPickupAnyHand(user, syringe);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.HasComponent<DoAfterComponent>(user), Is.True,
                    "a human must be able to run a do-after");
                Assert.That(pickedUp, Is.True, "the user should hold the injector");
            });

            var beakerVolumeBefore = beakerSolution.Volume;
            var syringeVolumeBefore = syringeSolution.Volume;

            // The syringe draw mode is instant, so the resulting draw proves the container do-after ran.
            var containerEv = new AfterInteractEvent(user, syringe, beaker,
                entMan.GetComponent<TransformComponent>(beaker).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(syringe, containerEv);

            Assert.Multiple(() =>
            {
                Assert.That(containerEv.Handled, Is.True,
                    "a valid user must handle the container interaction");
                Assert.That(beakerSolution.Volume, Is.LessThan(beakerVolumeBefore),
                    "the container do-after must draw solution from the beaker");
                Assert.That(syringeSolution.Volume, Is.GreaterThan(syringeVolumeBefore),
                    "the container do-after must fill the syringe");
            });

            // Using the injector on a mob has a non-zero delay, so the do-after stays active.
            var mobEv = new AfterInteractEvent(user, syringe, mobTarget,
                entMan.GetComponent<TransformComponent>(mobTarget).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(syringe, mobEv);

            Assert.Multiple(() =>
            {
                Assert.That(mobEv.Handled, Is.True,
                    "a valid user must handle the mob interaction");
                Assert.That(entMan.GetComponent<DoAfterComponent>(user).DoAfters, Is.Not.Empty,
                    "a valid user should still get the injector do-after");
            });
        });

        await pair.CleanReturnAsync();
    }
}
