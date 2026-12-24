// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Shared.Follower;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Reproduces the production line "system.physics: Found invalid contact index of 0 on fix1 /
/// &lt;observer&gt;, expected 0". A ghost or observer standing in a camera light collides with its
/// GhostImpassable fixture. Following a target that sits inside a container moves the observer
/// into that container and drops its fixture proxies, but the old contact used to stay alive.
/// </summary>
[TestFixture]
public sealed class PhysicsFollowerContactTest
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
    public async Task FollowingContainedTargetDoesNotLeaveStaleContact()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var containers = server.System<SharedContainerSystem>();
        var followerSystem = server.System<FollowerSystem>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid observer = default;
        EntityUid core = default;
        EntityUid brain = default;

        try
        {
            await server.WaitPost(() =>
            {
                // The camera's light fixture has a GhostImpassable mask, the observer's fix1
                // fixture has the GhostImpassable layer, so the two form a contact.
                entMan.SpawnEntity("SurveillanceCameraSecurity", map.GridCoords);
                observer = entMan.SpawnEntity("AdminObserver", map.GridCoords);
            });

            await server.WaitRunTicks(3);

            await server.WaitAssertion(() =>
            {
                var fixtures = entMan.GetComponent<FixturesComponent>(observer);
                Assert.That(fixtures.Fixtures["fix1"].Contacts, Is.Not.Empty,
                    "the observer must have a contact with the surveillance camera light");
            });

            await server.WaitPost(() =>
            {
                // The station AI brain lives inside the AI core container. Following it reparents
                // the observer into the container and removes its broadphase proxies.
                core = entMan.SpawnEntity("PlayerStationAiEmpty", new EntityCoordinates(map.Grid, 0.5f, 0.5f));
                brain = entMan.SpawnEntity("StationAiBrain", new EntityCoordinates(map.Grid, 0.5f, 0.5f));

                Assert.That(containers.TryGetContainer(core, StationAiCoreComponent.Container, out var container),
                    Is.True, "the AI core must have a brain container");
                Assert.That(containers.Insert(brain, container!), Is.True,
                    "the AI brain must be insertable into the core");

                errors.Clear();
                followerSystem.StartFollowingEntity(observer, brain);
            });

            await server.WaitRunTicks(3);

            await server.WaitAssertion(() =>
            {
                var invalid = errors.Snapshot()
                    .Where(message => message.Contains("Found invalid contact index"))
                    .ToArray();
                Assert.That(invalid, Is.Empty,
                    "following a contained target must not leave a stale physics contact: " + string.Join(" | ", invalid));

                Assert.That(entMan.GetComponent<FixturesComponent>(observer).Fixtures["fix1"].ProxyCount,
                    Is.Zero, "the observer must not keep fixture proxies once it is inside the container");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
