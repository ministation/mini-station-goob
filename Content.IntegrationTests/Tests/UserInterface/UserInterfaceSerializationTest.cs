// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Shared.Storage;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.UserInterface;

/// <summary>
/// Open interfaces keep their actors as entity references. A save that skips a non-savable actor
/// (player mobs and ghosts use "save: false") used to write that reference as invalid and log
/// "entity_serializer: Encountered a reference to a missing entity: ... while serializing барная полка (..., ShelfBar)".
/// </summary>
[TestFixture]
public sealed class UserInterfaceSerializationTest
{
    private const string ShelfPrototypeId = "ShelfBar";

    /// <summary>
    /// Opening the shelf's storage as a non-savable player mob must not leave the mob in the saved grid.
    /// </summary>
    [Test]
    public async Task NonSavableActorIsClosedBeforeSave()
    {
        var save = await SaveGridWithOpenStorageUi("MobHuman", mapSavable: false);

        Assert.That(save.ReferenceErrors, Is.Empty,
            $"a grid save must not reference skipped interface actors: {string.Join('\n', save.ReferenceErrors)}");
        Assert.That(save.Yaml, Does.Not.Contain("- invalid"),
            "the saved grid must not contain invalid entity references");
        Assert.That(save.ActorStillOpen, Is.False, "the non-savable actor was closed before serialization");
    }

    /// <summary>
    /// A savable actor is part of the save and must stay open after it.
    /// </summary>
    [Test]
    public async Task SavableActorIsKept()
    {
        var save = await SaveGridWithOpenStorageUi("Crowbar", mapSavable: true);

        Assert.That(save.ReferenceErrors, Is.Empty, "a savable actor must not be pruned");
        Assert.That(save.Yaml, Does.Not.Contain("- invalid"),
            "the saved grid must not contain invalid entity references");
        Assert.That(save.ActorStillOpen, Is.True, "a savable actor must stay open");
    }

    private static async Task<(string Yaml, string[] ReferenceErrors, bool ActorStillOpen)> SaveGridWithOpenStorageUi(
        string actorPrototypeId,
        bool mapSavable)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var ui = entMan.System<SharedUserInterfaceSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        var yaml = string.Empty;
        var actorStillOpen = false;

        try
        {
            await server.WaitAssertion(() =>
            {
                var shelf = entMan.SpawnEntity(ShelfPrototypeId, map.GridCoords);
                var actor = entMan.SpawnEntity(actorPrototypeId, map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(actor).EntityPrototype?.MapSavable, Is.EqualTo(mapSavable),
                    "the actor prototype's savability is what this test relies on");
                Assert.That(ui.TryOpenUi(shelf, StorageComponent.StorageUiKey.Key, actor), Is.True,
                    "failed to open the shelf's storage for the actor");

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
                yaml = writer.ToString();
                actorStillOpen = ui.GetActors(shelf, StorageComponent.StorageUiKey.Key).Contains(actor);
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = errors.Snapshot()
            .Where(message => message.Contains("Encountered a reference to a missing entity"))
            .ToArray();

        await pair.CleanReturnAsync();
        return (yaml, referenceErrors, actorStillOpen);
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
