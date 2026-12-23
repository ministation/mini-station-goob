// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.Shared.Roles;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class GuildMasterGearTest
{
    [Test]
    public async Task GuildMasterKitFitsEveryBagChoice()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var protoMan = server.ProtoMan;
            var storage = server.System<SharedStorageSystem>();
            var gear = protoMan.Index<StartingGearPrototype>("AdventurerGuildMasterGear");
            Assert.That(gear.Storage.TryGetValue("back", out var items), Is.True, "Guild master gear must fill the backpack");
            Assert.That(items, Is.Not.Empty);

            var failures = new List<string>();
            foreach (var bagId in new[] { "ClothingBackpack", "ClothingBackpackSatchel", "ClothingBackpackDuffel", "ClothingBackpackMessenger" })
            {
                var bag = entMan.SpawnEntity(bagId, map.GridCoords);
                foreach (var item in items!)
                {
                    var spawned = entMan.SpawnEntity(item, map.GridCoords);
                    if (!storage.Insert(bag, spawned, out _, out var reason, playSound: false))
                        failures.Add($"{bagId} cannot fit {item}: {reason}");
                }
            }

            Assert.That(failures, Is.Empty, string.Join("; ", failures));
        });
        await pair.CleanReturnAsync();
    }
}
