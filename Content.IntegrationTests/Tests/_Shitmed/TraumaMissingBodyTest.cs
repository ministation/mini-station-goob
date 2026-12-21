// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared.Body.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Shitmed;

/// <summary>
/// Reproduces the production line "system.trauma: Can't resolve
/// \"Content.Shared.Body.Components.BodyComponent\" on entity обезьяна (ОБ-984)
/// (2473016/n2473016, MobMonkey)!" logged at round end. An admin removed the monkey's
/// <see cref="BodyComponent"/> with rmcomp, leaving its body parts pointing at a body that no
/// longer has that component. When the round was flushed, removing the woundables called
/// <see cref="TraumaSystem.UpdateBodyBoneAlert"/> and each removal logged a resolve error.
/// </summary>
[TestFixture]
[TestOf(typeof(TraumaSystem))]
public sealed class TraumaMissingBodyTest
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
    public async Task DeletingWoundablesOfBodyWithoutBodyComponentDoesNotLogResolveError()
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
            EntityUid monkey = default;

            await server.WaitPost(() =>
            {
                monkey = entMan.SpawnEntity("MobMonkey", map.GridCoords);
            });

            await server.WaitRunTicks(2);

            await server.WaitPost(() =>
            {
                Assert.That(entMan.TryGetComponent<BodyComponent>(monkey, out var body), Is.True,
                    "MobMonkey must have a body for this test to reproduce the bug");
                Assert.That(body!.RootContainer.ContainedEntity, Is.Not.Null,
                    "MobMonkey must have spawned its body parts for this test to reproduce the bug");

                // Removing body parts must also remove their wounds: a wound on a body without
                // BodyComponent used to crash PainSystem.OnPainRemoved.
                var chest = body.RootContainer.ContainedEntity.Value;
                Assert.That(entMan.System<WoundSystem>().TryInduceWound(chest, "Blunt", 1f, out _),
                    Is.True,
                    "MobMonkey's chest must accept a wound for this test to cover wound removal");

                // Same as the admin rmcomp Body command from the production log.
                entMan.RemoveComponent<BodyComponent>(monkey);

                errors.Clear();
                entMan.DeleteEntity(monkey);
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var resolveErrors = errors.Snapshot()
                    .Where(message => message.Contains("Can't resolve") && message.Contains(nameof(BodyComponent)))
                    .ToArray();
                Assert.That(resolveErrors, Is.Empty,
                    $"removing body parts must not resolve a missing BodyComponent: {string.Join('\n', resolveErrors)}");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
