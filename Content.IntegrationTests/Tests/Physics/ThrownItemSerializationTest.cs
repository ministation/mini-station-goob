// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Shared._Trauma.Throwing;
using Content.Shared.Throwing;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Physics;

/// <summary>
/// A thrown item saved mid-flight must not reference a thrower that the same save skips.
/// The production log line was
/// "entity_serializer: Encountered a reference to a missing entity: ... while serializing маленькая тарелка (..., FoodPlateSmall)".
/// </summary>
[TestFixture]
[TestOf(typeof(ThrownItemComponent))]
[TestOf(typeof(PredictedThrownItemComponent))]
public sealed class ThrownItemSerializationTest
{
    /// <summary>
    /// Player mobs use "save: false", so the serializer skips them. When such a mob throws a plate and the
    /// map is saved while it is in flight, the thrower reference used to be written as invalid and log an error.
    /// </summary>
    [Test]
    public async Task NonSavableThrowerIsNotSerialized()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var throwing = entMan.System<ThrowingSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid plate = default;
        EntityUid mob = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                plate = entMan.SpawnEntity("FoodPlateSmall", map.GridCoords);
                mob = entMan.SpawnEntity("MobHuman", map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(mob).EntityPrototype?.MapSavable, Is.False,
                    "player mobs are expected to be non-savable, otherwise this test would not reproduce the error");

                throwing.TryThrow(plate, new Vector2(1, 0), user: mob);

                Assert.That(entMan.TryGetComponent<ThrownItemComponent>(plate, out var thrown), Is.True);
                Assert.That(thrown!.Thrower, Is.EqualTo(mob));
                Assert.That(entMan.TryGetComponent<PredictedThrownItemComponent>(plate, out var predicted), Is.True);
                Assert.That(predicted!.Thrower, Is.EqualTo(mob));

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveMap(map.MapUid, writer), Is.True, "failed to save the map");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = errors.Snapshot()
            .Where(message => message.Contains("Encountered a reference to a missing entity"))
            .ToArray();
        Assert.That(referenceErrors, Is.Empty,
            $"a map save must not reference entities it skips: {string.Join('\n', referenceErrors)}");
        Assert.That(yaml, Does.Contain("FoodPlateSmall"),
            "the thrown plate must be part of the save, otherwise the check is vacuous");
        Assert.That(yaml, Does.Contain("thrownTime"),
            "the plate's thrown state must be part of the save");
        Assert.That(yaml, Does.Not.Contain("thrower: invalid"),
            "the saved map must not contain an invalid thrower reference");

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ThrownItemComponent>(plate).Thrower, Is.Null,
                    "the skipped thrower was cleared before serialization");
                Assert.That(entMan.GetComponent<PredictedThrownItemComponent>(plate).Thrower, Is.Null,
                    "the skipped thrower was cleared from the predicted component");
            });
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// A savable thrower is part of the save and must stay referenced after it.
    /// </summary>
    [Test]
    public async Task SavableThrowerIsKept()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var throwing = entMan.System<ThrowingSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid plate = default;
        EntityUid thrower = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                plate = entMan.SpawnEntity("FoodPlateSmall", map.GridCoords);
                thrower = entMan.SpawnEntity("Crowbar", map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(thrower).EntityPrototype?.MapSavable, Is.True);

                throwing.TryThrow(plate, new Vector2(1, 0), user: thrower);

                Assert.That(entMan.TryGetComponent<ThrownItemComponent>(plate, out var thrown), Is.True);
                Assert.That(thrown!.Thrower, Is.EqualTo(thrower));
                Assert.That(entMan.TryGetComponent<PredictedThrownItemComponent>(plate, out var predicted), Is.True);
                Assert.That(predicted!.Thrower, Is.EqualTo(thrower));

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = errors.Snapshot()
            .Where(message => message.Contains("Encountered a reference to a missing entity"))
            .ToArray();
        Assert.That(referenceErrors, Is.Empty, string.Join('\n', referenceErrors));
        Assert.That(yaml, Does.Not.Contain("thrower: invalid"));
        Assert.That(yaml, Does.Match(@"thrower: \d+"),
            "a savable thrower is part of the grid and must be written as a reference");

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ThrownItemComponent>(plate).Thrower, Is.EqualTo(thrower),
                    "savable throwers must not be pruned");
                Assert.That(entMan.GetComponent<PredictedThrownItemComponent>(plate).Thrower, Is.EqualTo(thrower),
                    "savable throwers must not be pruned from the predicted component");
            });
        });

        await pair.CleanReturnAsync();
    }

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

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }
}
