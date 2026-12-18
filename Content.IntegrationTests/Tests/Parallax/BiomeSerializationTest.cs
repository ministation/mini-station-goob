// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server.Parallax;
using Content.Shared.Parallax.Biomes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Parallax;

/// <summary>
/// A biome tracks the entities it spawned per chunk in <see cref="BiomeComponent.LoadedEntities"/>.
/// If a tracked entity is deleted while its chunk stays loaded, it stayed in the dictionary until the
/// chunk unloaded. Saving such a map failed with
/// "entity_serializer: Caught exception while serializing component Biome of entity Map Entity ...":
/// two deleted EntityUids in the same chunk both serialized as "invalid", causing a duplicate YAML
/// mapping key exception. The test also checks that a live non-savable tracked entity is dropped
/// instead of being written as a reference to a missing entity.
/// </summary>
[TestFixture]
[TestOf(typeof(BiomeSystem))]
public sealed class BiomeSerializationTest
{
    [Test]
    public async Task SavingMapWithDeletedBiomeEntitiesSucceeds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        var chunk = new Vector2i(0, 0);
        var liveTile = new Vector2i(1, 1);
        var firstDeadTile = new Vector2i(2, 2);
        var secondDeadTile = new Vector2i(3, 3);
        var nonSavableTile = new Vector2i(4, 4);

        EntityUid live = default;
        EntityUid nonSavable = default;
        EntityUid firstDead = default;
        EntityUid secondDead = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                var biome = entMan.EnsureComponent<BiomeComponent>(map.MapUid);

                live = entMan.SpawnEntity("FoodPlateSmall", map.GridCoords);
                nonSavable = entMan.SpawnEntity("MobHuman", map.GridCoords);
                firstDead = entMan.SpawnEntity("FoodPlateSmall", map.GridCoords);
                secondDead = entMan.SpawnEntity("FoodPlateSmall", map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(nonSavable).EntityPrototype?.MapSavable,
                    Is.False, "player mobs are expected to be non-savable");

                // Both deleted entities belonged to the same chunk in the production log.
                // Set the tracking state directly to reproduce that state deterministically.
                var loadedEntities = GetLoadedEntities(biome);
                loadedEntities[chunk] = new Dictionary<EntityUid, Vector2i>
                {
                    { live, liveTile },
                    { nonSavable, nonSavableTile },
                    { firstDead, firstDeadTile },
                    { secondDead, secondDeadTile },
                };

                entMan.DeleteEntity(firstDead);
                entMan.DeleteEntity(secondDead);

                Assert.That(entMan.Deleted(firstDead), Is.True);
                Assert.That(entMan.Deleted(secondDead), Is.True);

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveMap(map.MapUid, writer), Is.True,
                    "saving a map whose biome tracks deleted entities must not fail");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var saveErrors = errors.Snapshot()
            .Where(message =>
                message.Contains("Caught exception while serializing component Biome")
                || message.Contains("Encountered a reference to a deleted entity")
                || message.Contains("Encountered a reference to a missing entity"))
            .ToArray();
        Assert.That(saveErrors, Is.Empty, string.Join('\n', saveErrors));

        Assert.That(yaml, Does.Contain("type: Biome"),
            "the biome component must still be written to the saved map");

        await server.WaitAssertion(() =>
        {
            var biome = entMan.GetComponent<BiomeComponent>(map.MapUid);
            var loadedEntities = GetLoadedEntities(biome);
            var modifiedTiles = GetModifiedTiles(biome);
            Assert.Multiple(() =>
            {
                Assert.That(loadedEntities[chunk].ContainsKey(firstDead), Is.False,
                    "the deleted entity must be removed from the biome's loaded entities");
                Assert.That(loadedEntities[chunk].ContainsKey(secondDead), Is.False,
                    "the deleted entity must be removed from the biome's loaded entities");
                Assert.That(loadedEntities[chunk].ContainsKey(live), Is.True,
                    "a live tracked entity must stay in the biome's loaded entities");
                Assert.That(loadedEntities[chunk].ContainsKey(nonSavable), Is.False,
                    "a non-savable tracked entity must be removed from the biome's loaded entities");
                Assert.That(entMan.Deleted(nonSavable), Is.False,
                    "dropping a non-savable tracked entity must not delete it");
                Assert.That(modifiedTiles[chunk].Contains(firstDeadTile), Is.True,
                    "the deleted entity's tile must be marked as modified");
                Assert.That(modifiedTiles[chunk].Contains(secondDeadTile), Is.True,
                    "the deleted entity's tile must be marked as modified");
                Assert.That(modifiedTiles[chunk].Contains(nonSavableTile), Is.True,
                    "the non-savable entity's tile must be marked as modified");
            });
        });

        await pair.CleanReturnAsync();
    }

    // BiomeComponent restricts field access to SharedBiomeSystem; use reflection like other
    // serialization tests that set up stale component state.
    private static Dictionary<Vector2i, Dictionary<EntityUid, Vector2i>> GetLoadedEntities(BiomeComponent biome)
    {
        return (Dictionary<Vector2i, Dictionary<EntityUid, Vector2i>>)
            typeof(BiomeComponent).GetField(nameof(BiomeComponent.LoadedEntities))!.GetValue(biome)!;
    }

    private static Dictionary<Vector2i, HashSet<Vector2i>> GetModifiedTiles(BiomeComponent biome)
    {
        return (Dictionary<Vector2i, HashSet<Vector2i>>)
            typeof(BiomeComponent).GetField(nameof(BiomeComponent.ModifiedTiles))!.GetValue(biome)!;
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
