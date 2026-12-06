// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._Shitmed;

/// <summary>
/// A trauma whose target or holding woundable was already deleted must still serialize the same
/// values (null stays null, missing entity becomes <see cref="NetEntity.Invalid"/>) without
/// logging a resolve error for every entity state sent to a client.
/// </summary>
[TestFixture]
[TestOf(typeof(TraumaComponent))]
public sealed class TraumaStateTest
{
    [Test]
    public async Task DeletedTraumaTargetsSerializeWithoutResolveErrors()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var traumaSystem = server.System<TraumaSystem>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        try
        {
            EntityUid holder = default;
            EntityUid alive = default;
            EntityUid deleted = default;
            NetEntity aliveNet = default;
            TraumaComponentState? emptyState = null;
            TraumaComponentState? aliveState = null;
            TraumaComponentState? deletedState = null;

            await server.WaitPost(() =>
            {
                holder = entMan.SpawnEntity(null, map.GridCoords);
                var trauma = entMan.AddComponent<TraumaComponent>(holder);
                alive = entMan.SpawnEntity(null, map.GridCoords);
                deleted = entMan.SpawnEntity(null, map.GridCoords);
                aliveNet = entMan.GetNetEntity(alive);

                trauma.TraumaTarget = null;
                trauma.HoldingWoundable = null;
                emptyState = GetState(entMan, traumaSystem, holder, trauma);

                trauma.TraumaTarget = alive;
                trauma.HoldingWoundable = alive;
                aliveState = GetState(entMan, traumaSystem, holder, trauma);

                entMan.DeleteEntity(deleted);
                trauma.TraumaTarget = deleted;
                trauma.HoldingWoundable = deleted;
                errors.Clear();
                deletedState = GetState(entMan, traumaSystem, holder, trauma);
            });

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(emptyState, Is.Not.Null);
                    Assert.That(emptyState!.TraumaTarget, Is.Null);
                    Assert.That(emptyState.HoldingWoundable, Is.Null);

                    Assert.That(aliveState, Is.Not.Null);
                    Assert.That(aliveState!.TraumaTarget, Is.EqualTo(aliveNet));
                    Assert.That(aliveState.HoldingWoundable, Is.EqualTo(aliveNet));

                    Assert.That(deletedState, Is.Not.Null);
                    Assert.That(deletedState!.TraumaTarget, Is.EqualTo(NetEntity.Invalid));
                    Assert.That(deletedState.HoldingWoundable, Is.EqualTo(NetEntity.Invalid));

                    Assert.That(errors.Snapshot().Where(m => m.Contains("Can't resolve")), Is.Empty,
                        "serializing a deleted trauma target must not log resolve errors");
                });
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }

    private static TraumaComponentState? GetState(
        IEntityManager entMan,
        TraumaSystem traumaSystem,
        EntityUid holder,
        TraumaComponent trauma)
    {
        var getState = new ComponentGetState(null, GameTick.Zero);
        traumaSystem.RaiseComponentEvent(holder, trauma, ref getState);
        return getState.State as TraumaComponentState;
    }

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
}
