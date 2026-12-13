// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Power.Generation.Teg;
using Content.Shared.NodeContainer;
using Content.Shared.Power;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Power;

/// <summary>
/// Reproduces the production line "system.teg: Can't resolve
/// \"Content.Server.Power.Generation.Teg.TegCirculatorComponent\" on entity 9731997/n0D!".
/// Node groups are rebuilt later in the frame, so a circulator destroyed earlier in the frame stays
/// referenced by a group that still reports itself as fully built when the power tick fires.
/// </summary>
[TestFixture]
[TestOf(typeof(TegSystem))]
public sealed class TegDeletedCirculatorTest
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

    [Test]
    public async Task PowerChangeAfterCirculatorDeletedDoesNotResolveIt()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid generator = default;
        EntityUid circulatorA = default;
        TegNodeGroup group = default!;

        try
        {
            await server.WaitPost(() =>
            {
                var mapSystem = server.System<SharedMapSystem>();
                var transform = server.System<SharedTransformSystem>();

                // TegNodeGenerator wants circulators on the tiles it faces and its opposite,
                // rotated a quarter turn from those directions.
                var generatorDir = Direction.East;
                var circulatorADir = generatorDir.GetClockwise90Degrees();
                var circulatorBDir = generatorDir.GetOpposite().GetClockwise90Degrees();

                var tile = new Tile(map.Tile.Tile.TypeId);
                foreach (var offset in new[] { Vector2i.Zero, generatorDir.ToIntVec(), generatorDir.GetOpposite().ToIntVec() })
                {
                    mapSystem.SetTile(map.Grid.Owner, map.Grid.Comp,
                        new EntityCoordinates(map.Grid, offset), tile);
                }

                EntityUid Place(string prototype, Vector2i offset, Direction rotation)
                {
                    var uid = entMan.SpawnEntity(prototype, map.GridCoords);
                    var xform = entMan.GetComponent<TransformComponent>(uid);
                    xform.LocalRotation = rotation.ToAngle();
                    Assert.That(transform.AnchorEntity((uid, xform, (MetaDataComponent?) null),
                        new EntityCoordinates(map.Grid, offset)), Is.True,
                        $"failed to anchor {prototype} at {offset} facing {rotation}");
                    return uid;
                }

                generator = Place("TegCenter", Vector2i.Zero, generatorDir);
                circulatorA = Place("TegCirculator", generatorDir.ToIntVec(), circulatorADir);
                Place("TegCirculator", generatorDir.GetOpposite().ToIntVec(), circulatorBDir);

                server.System<NodeGroupSystem>().ForceUpdate();

                var nodes = entMan.GetComponent<NodeContainerComponent>(generator);
                Assert.That(nodes.Nodes["teg"].NodeGroup, Is.InstanceOf<TegNodeGroup>());
                group = (TegNodeGroup) nodes.Nodes["teg"].NodeGroup!;
                Assert.That(group.IsFullyBuilt, Is.True, "the TEG parts must form a fully built group");
            });

            await server.WaitPost(() =>
            {
                // The group keeps the dead reference until NodeGroupSystem rebuilds it in a later update.
                entMan.DeleteEntity(circulatorA);
                Assert.That(group.IsFullyBuilt, Is.True, "the test must reproduce the stale fully built group");

                var powerChanged = new PowerChangedEvent(true, 0f);
                entMan.EventBus.RaiseLocalEvent(generator, ref powerChanged);
            });

            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var resolveErrors = errors.Snapshot()
                    .Where(message => message.Contains("Can't resolve") && message.Contains(nameof(TegCirculatorComponent)))
                    .ToArray();
                Assert.That(resolveErrors, Is.Empty,
                    $"a destroyed circulator must not be resolved from a stale TEG group: {string.Join('\n', resolveErrors)}");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
