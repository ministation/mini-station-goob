// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server.Station.Systems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class FactionRadioTest
{
    [Test]
    public async Task FactionHeadsetsOnlyHaveFactionChannel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var inv = server.System<InventorySystem>();
        var spawning = server.System<StationSpawningSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var (job, expected) in new[] { ("NFPirate", "Freelance"), ("TypanPatrol", "Typan") })
            {
                // IPC has no ears slot, so pin a species that can wear the faction headset.
                var mob = spawning.SpawnPlayerMob(map.GridCoords, job, HumanoidCharacterProfile.RandomWithSpecies("Human"), station: null);
                Assert.That(inv.TryGetSlotEntity(mob, "ears", out var ears), Is.True, $"{job} ears");
                var holder = entMan.GetComponent<EncryptionKeyHolderComponent>(ears!.Value);
                Assert.That(holder.Channels.Select(c => c.Id), Is.EquivalentTo(new[] { expected }), $"{job} channels");
            }
        });

        await pair.CleanReturnAsync();
    }
}
