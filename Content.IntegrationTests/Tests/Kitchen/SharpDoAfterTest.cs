// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Kitchen.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Content.Shared.Kitchen.Components;
using Content.Shared.Nutrition.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Kitchen;

/// <summary>
/// A mob without a <see cref="DoAfterComponent"/> (e.g. a holo clown guardian) can hold a sharp item and
/// interact with a butcherable target, so it used to be passed to
/// <see cref="SharedDoAfterSystem.TryStartDoAfter"/> as the user, which logged
/// "Attempting to start a doAfter with invalid user".
/// </summary>
[TestFixture]
[TestOf(typeof(SharpSystem))]
public sealed class SharpDoAfterTest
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
    public async Task GuardianWithKnifeDoesNotStartButcherDoAfter()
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
                var knife = entMan.SpawnEntity("KitchenKnife", map.GridCoords);
                var target = entMan.SpawnEntity("BedsheetWhite", map.GridCoords);

                Assert.Multiple(() =>
                {
                    Assert.That(entMan.HasComponent<DoAfterComponent>(user), Is.False,
                        "the holo clown guardian must not have a DoAfterComponent");
                    Assert.That(entMan.HasComponent<SharpComponent>(knife), Is.True,
                        "the test knife must be sharp");
                    Assert.That(entMan.HasComponent<ButcherableComponent>(target), Is.True,
                        "the test target must be butcherable");
                });

                errors.Clear();

                var ev = new AfterInteractEvent(user, knife, target,
                    entMan.GetComponent<TransformComponent>(target).Coordinates, true);
                entMan.EventBus.RaiseLocalEvent(knife, ev);

                Assert.That(errors.Snapshot(), Is.Empty,
                    "butchering as a user without DoAfterComponent must not start a do-after or log an error");
                Assert.That(entMan.GetComponent<SharpComponent>(knife).Butchering, Is.Empty,
                    "a rejected butcher do-after must not leave the target marked as being butchered");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task UserWithDoAfterStartsButcherDoAfter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();

        await server.WaitPost(() =>
        {
            var user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var knife = entMan.SpawnEntity("KitchenKnife", map.GridCoords);
            var target = entMan.SpawnEntity("BedsheetWhite", map.GridCoords);

            Assert.That(entMan.HasComponent<DoAfterComponent>(user), Is.True,
                "a human must be able to run a do-after");

            var ev = new AfterInteractEvent(user, knife, target,
                entMan.GetComponent<TransformComponent>(target).Coordinates, true);
            entMan.EventBus.RaiseLocalEvent(knife, ev);

            Assert.That(entMan.GetComponent<DoAfterComponent>(user).DoAfters, Is.Not.Empty,
                "a valid user should still get the butcher do-after");
            Assert.That(entMan.GetComponent<SharpComponent>(knife).Butchering, Does.Contain(target),
                "the target should be marked as being butchered");
        });

        await pair.CleanReturnAsync();
    }
}
