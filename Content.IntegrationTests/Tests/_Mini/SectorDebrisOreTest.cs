// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Procedural;
using Content.Server.Shuttles.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Parallax.Biomes.Layers;
using Content.Shared.Procedural;
using Content.Shared.Procedural.DungeonLayers;
using Content.Shared.Procedural.PostGeneration;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorDebrisOreTest
{
    private static readonly string[] OreEntities =
    {
        "AsteroidRockTin",
        "AsteroidRockQuartz",
        "AsteroidRockCoal",
        "AsteroidRockSalt",
        "AsteroidRockGold",
        "AsteroidRockSilver",
        "AsteroidRockPlasma",
        "AsteroidRockUranium",
        "AsteroidRockBananium",
        "AsteroidRockArtifactFragment",
    };

    [Test]
    public async Task OreDebrisPrototypesAreConfigured()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var compFactory = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var proto = server.ProtoMan;
            Assert.That(proto.HasIndex<DungeonConfigPrototype>("ChunkDebris"), Is.True);
            Assert.That(proto.HasIndex<DungeonConfigPrototype>("ChunkDebrisSmall"), Is.True);
            Assert.That(proto.HasIndex<BiomeTemplatePrototype>("SpaceDebris"), Is.True);
            Assert.That(proto.HasIndex<BiomeTemplatePrototype>("SpaceDebrisOre"), Is.True);

            var template = proto.Index<BiomeTemplatePrototype>("SpaceDebrisOre");
            var rockCount = template.Layers
                .OfType<BiomeEntityLayer>()
                .SelectMany(layer => layer.Entities)
                .Count(entity => entity.Id == "AsteroidRock");
            Assert.That(rockCount, Is.GreaterThan(0), "SpaceDebrisOre must spawn AsteroidRock walls");

            foreach (var id in new[] { "ChunkDebrisOre", "ChunkDebrisSmallOre" })
            {
                var config = proto.Index<DungeonConfigPrototype>(id);
                var biome = config.Layers.OfType<BiomeDunGen>().Single();
                Assert.That(biome.BiomeTemplate.Id, Is.EqualTo("SpaceDebrisOre"), $"{id} must use SpaceDebrisOre");

                var ores = config.Layers.OfType<OreDunGen>().ToList();
                Assert.That(ores, Has.Count.EqualTo(OreEntities.Length), $"{id} must have one vein layer per ore");
                Assert.That(ores.Select(ore => ore.Replacement?.Id), Is.All.EqualTo("AsteroidRock"));
                Assert.That(ores.Select(ore => ore.Entity.Id), Is.EquivalentTo(OreEntities));
            }

            var station = proto.Index<EntityPrototype>("StandardNanotrasenStation");
            Assert.That(station.TryGetComponent<GridSpawnComponent>(out var spawn, compFactory), Is.True,
                "StandardNanotrasenStation must have GridSpawn");
            Assert.That(spawn!.Groups.TryGetValue("wrecks", out var rawGroup), Is.True, "wrecks group missing");
            var wrecks = rawGroup as DungeonSpawnGroup;
            Assert.That(wrecks, Is.Not.Null, "wrecks must be a DungeonSpawnGroup");
            Assert.Multiple(() =>
            {
                Assert.That(wrecks!.MinimumDistance, Is.EqualTo(150f));
                Assert.That(wrecks.MaximumDistance, Is.EqualTo(2000f));
                Assert.That(wrecks.TileCapScaleAtMin, Is.EqualTo(0.6f));
                Assert.That(wrecks.TileCapScaleAtMax, Is.EqualTo(2.2f));
                Assert.That(wrecks.MinCount, Is.EqualTo(20));
                Assert.That(wrecks.MaxCount, Is.EqualTo(28));
                Assert.That(wrecks.Protos.Select(p => p.Id), Does.Contain("ChunkDebrisOre"));
                Assert.That(wrecks.Protos.Select(p => p.Id), Does.Contain("ChunkDebrisSmallOre"));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OreDebrisChunksGenerateOreRocks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var proto = server.ProtoMan;
        var maps = server.System<SharedMapSystem>();
        var dungeon = server.System<DungeonSystem>();

        var configs = new[] { ("ChunkDebrisOre", 12345), ("ChunkDebrisSmallOre", 67890) };
        var mapIds = new Dictionary<string, MapId>();
        var tasks = new Dictionary<string, Task<List<Dungeon>>>();

        await server.WaitPost(() =>
        {
            foreach (var (id, seed) in configs)
            {
                maps.CreateMap(out var mapId);
                mapIds[id] = mapId;
                var grid = maps.CreateGridEntity(mapId);
                var config = proto.Index<DungeonConfigPrototype>(id);
                tasks[id] = dungeon.GenerateDungeonAsync(config, grid.Owner, grid.Comp, Vector2i.Zero, seed);
            }
        });

        for (var i = 0; i < 2000 && tasks.Values.Any(task => !task.IsCompleted); i++)
        {
            await server.WaitRunTicks(10);
        }

        Assert.That(tasks.Values.All(task => task.IsCompleted), Is.True, "dungeon generation timed out");
        await Task.WhenAll(tasks.Values);
        await server.WaitIdleAsync();

        foreach (var (id, _) in configs)
        {
            var counts = new Dictionary<string, int>();
            await server.WaitAssertion(() =>
            {
                var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
                while (query.MoveNext(out _, out var meta, out var xform))
                {
                    if (xform.MapID != mapIds[id])
                        continue;

                    var protoId = meta.EntityPrototype?.ID;
                    if (protoId == null)
                        continue;

                    counts.TryGetValue(protoId, out var count);
                    counts[protoId] = count + 1;
                }
            });

            var oreCounts = OreEntities.ToDictionary(entity => entity, entity => counts.GetValueOrDefault(entity));
            var oreTotal = oreCounts.Values.Sum();
            var rockCount = counts.GetValueOrDefault("AsteroidRock");
            var summary = string.Join(", ", oreCounts.Select(kv => $"{kv.Key}={kv.Value}"));
            TestContext.Progress.WriteLine($"{id}: AsteroidRock={rockCount}, oreTotal={oreTotal}, {summary}");

            Assert.That(rockCount, Is.GreaterThan(0), $"{id} must leave some plain AsteroidRock walls");
            Assert.That(oreTotal, Is.GreaterThan(0), $"{id} must generate ore rocks");
            Assert.That(oreCounts.Values, Is.All.GreaterThan(0), $"{id} must generate every ore type: {summary}");
        }

        await pair.CleanReturnAsync();
    }
}
