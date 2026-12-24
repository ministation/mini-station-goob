// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.IntegrationTests.Pair;
using Content.Shared.PDA;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class AdventurerDepartmentTest
{
    [Test]
    public async Task AdventurersHaveOwnDepartmentAndStarterKit()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var protoMan = server.ProtoMan;
            var jobs = server.System<SharedJobSystem>();
            var storage = server.System<SharedStorageSystem>();

            Assert.That(protoMan.TryIndex<DepartmentPrototype>("Adventurers", out var adventurers), Is.True,
                "Adventurers department must exist");
            Assert.That(adventurers!.Roles, Does.Contain(new ProtoId<JobPrototype>("Passenger")));
            Assert.That(adventurers.Roles, Does.Contain(new ProtoId<JobPrototype>("AdventurerGuildMaster")));

            var civilian = protoMan.Index<DepartmentPrototype>("Civilian");
            Assert.That(civilian.Roles, Does.Not.Contain(new ProtoId<JobPrototype>("Passenger")));
            Assert.That(civilian.Roles, Does.Not.Contain(new ProtoId<JobPrototype>("AdventurerGuildMaster")));

            Assert.That(jobs.TryGetPrimaryDepartment("Passenger", out var passengerDept), Is.True);
            Assert.That(passengerDept!.ID, Is.EqualTo("Adventurers"));
            Assert.That(jobs.TryGetPrimaryDepartment("AdventurerGuildMaster", out var guildMasterDept), Is.True);
            Assert.That(guildMasterDept!.ID, Is.EqualTo("Adventurers"));

            var gear = protoMan.Index<StartingGearPrototype>("PassengerGear");
            Assert.That(gear.Equipment.TryGetValue("id", out var idSlot), Is.True);
            Assert.That(idSlot, Is.EqualTo(new EntProtoId("AdventurerPDA")));
            Assert.That(gear.Equipment.TryGetValue("pocket1", out var pocket1), Is.True);
            Assert.That(pocket1, Is.EqualTo(new EntProtoId("FlashlightLantern")));

            var pda = (PdaComponent) protoMan.Index<EntityPrototype>("AdventurerPDA").Components["Pda"].Component;
            Assert.That(pda.IdCard, Is.EqualTo(new EntProtoId("AdventurerIDCard")));
            Assert.That(protoMan.HasIndex<EntityPrototype>("PassengerPDA"), Is.True,
                "PassengerPDA must stay available for other prototypes");
            Assert.That(protoMan.HasIndex<EntityPrototype>("PassengerIDCard"), Is.True,
                "PassengerIDCard must stay available for other prototypes");

            var roleLoadout = protoMan.Index<RoleLoadoutPrototype>("JobPassenger");
            Assert.That(roleLoadout.Groups, Does.Contain(new ProtoId<LoadoutGroupPrototype>("CommonBackpack")));
            Assert.That(roleLoadout.Groups, Does.Contain(new ProtoId<LoadoutGroupPrototype>("Survival")));

            Assert.That(gear.Storage.TryGetValue("back", out var items), Is.True, "PassengerGear must fill the backpack");
            Assert.That(items, Is.Not.Empty);

            var failures = new List<string>();
            foreach (var bagId in new[] { "ClothingBackpack", "ClothingBackpackSatchel", "ClothingBackpackDuffel", "ClothingBackpackMessenger" })
            {
                var bag = entMan.SpawnEntity(bagId, map.GridCoords);
                // The survival loadout runs before the job starting gear and puts a survival box into the bag.
                var survival = entMan.SpawnEntity("BoxSurvivalSlots", map.GridCoords);
                if (!storage.Insert(bag, survival, out _, out var survivalReason, playSound: false))
                    failures.Add($"{bagId} cannot fit survival box: {survivalReason}");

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
