// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._NF.StationEvents.Components;
using Content.Server.Procedural;
using Content.Server.StationEvents.Components;
using Content.Shared.Procedural;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF.Expedition;

[TestFixture]
public sealed class VgroidExpeditionTest
{
    private static readonly string[] VgroidConfigs =
    {
        "NFVGRoidBasalt", "NFVGRoidCave", "NFVGRoidChromite", "NFVGRoidScrap", "NFVGRoidSnow", "NFVGRoidCaveZombie"
    };

    private static readonly string[] VgroidEvents =
    {
        "BluespaceDungeonBasalt", "BluespaceDungeonCave", "BluespaceDungeonChromite",
        "BluespaceDungeonScrap", "BluespaceDungeonSnow", "BluespaceDungeonCaveZombie"
    };

    private static readonly string[] VgroidPrototypes =
    {
        "NFVGRoidInteriorRoomMarker",
        "NFBasaltElementalSpawner", "NFRockElementalSpawner", "NFChromiteElementalSpawner", "NFSnowElementalSpawner",
        "SpawnMobMercenaryEVAT1", "SpawnMobMercenaryEVAT2", "SpawnMobMercenaryEVAT3", "SpawnMobMercenaryCaptainEVA",
        "SpawnMobExplorerEVAT2", "SpawnMobExplorerEVAT3", "SpawnMobExplorerBoss",
        "SpawnMobBloodCultistAscended", "SpawnMobRogueScapT1", "SpawnMobRogueSiliconsT2", "SpawnMobRogueSiliconsT3",
        "SpawnMobRogueSiliconBossRandom", "NFAsteroidScrapBotWallSpawner",
        "SpawnMobArgocyteTiny", "SpawnMobArgocyteSmall", "SpawnMobArgocyteMedium", "SpawnMobArgocyteLeviathingExpeditions",
        "NFSpawnMobXenoT2", "NFSpawnMobXenoQueen",
        "NFVGRoidSpawnZombieSuit", "NFVGRoidSpawnZombieFast", "NFVGRoidSpawnZombieOdysseus", "NFVGRoidSpawnZombiePile",
        "NFWallRockScrapPile", "NFWallRockScrapPileCoal", "NFWallRockScrapPileBluespace",
    };

    [Test]
    public async Task VgroidConfigsEventsAndAtlasLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoManager = server.ResolveDependency<IPrototypeManager>();
        var compFactory = server.ResolveDependency<IComponentFactory>();
        var mapSys = entMan.System<SharedMapSystem>();
        var dungeonSys = entMan.System<DungeonSystem>();
        await server.WaitPost(() =>
        {
            foreach (var config in VgroidConfigs)
                Assert.That(protoManager.TryIndex<DungeonConfigPrototype>(config, out _), Is.True, $"Missing dungeon config {config}");

            foreach (var proto in VgroidPrototypes)
                Assert.That(protoManager.HasIndex<EntityPrototype>(proto), Is.True, $"Missing vgroid prototype {proto}");

            Assert.That(protoManager.HasIndex<TagPrototype>("NFVGRoidInterior"), Is.True, "Missing NFVGRoidInterior tag");

            foreach (var eventId in VgroidEvents)
            {
                var eventProto = protoManager.Index<EntityPrototype>(eventId);
                Assert.That(eventProto.TryGetComponent<StationEventComponent>(out var stationEvent, compFactory), Is.True,
                    $"{eventId} is missing StationEvent");
                Assert.That(eventProto.TryGetComponent<BluespaceErrorRuleComponent>(out var rule, compFactory), Is.True,
                    $"{eventId} is missing BluespaceErrorRule");

                Assert.That(stationEvent!.StartAnnouncement, Is.Not.Null.And.Not.Empty, $"{eventId} has no start announcement");
                Assert.That(stationEvent.EndAnnouncement, Is.Not.Null.And.Not.Empty, $"{eventId} has no end announcement");
                Assert.That(rule!.Groups, Is.Not.Empty, $"{eventId} has no spawn groups");

                foreach (var group in rule.Groups.Values)
                {
                    Assert.That(group.Protos, Is.Not.Empty, $"{eventId} group has no dungeon configs");
                    foreach (var dungeonProto in group.Protos)
                    {
                        Assert.That(protoManager.HasIndex<DungeonConfigPrototype>(dungeonProto), Is.True,
                            $"{eventId} references missing dungeon config {dungeonProto}");
                    }
                }
            }

            var room = protoManager.Index<DungeonRoomPrototype>("NFVGRoidInterior5x5a");
            var atlasMap = dungeonSys.GetOrCreateTemplate(room);
            Assert.That(mapSys.MapExists(atlasMap), Is.True, "Failed to load vgroidinterior atlas");
        });

        await pair.CleanReturnAsync();
    }
}