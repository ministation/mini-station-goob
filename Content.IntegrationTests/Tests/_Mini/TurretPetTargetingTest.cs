// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Shared._Mini.DonorPets;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Turrets;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class TurretPetTargetingTest
{
    [Test]
    public async Task TurretsHaveTargetSettingsAndIgnorePets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var targeting = server.System<TurretTargetSettingsSystem>();
        var map = await pair.CreateTestMap();

        var turretIds = new[]
        {
            "WeaponTurretHostile",
            "WeaponEnergyTurretSecurity",
            "WeaponTurretLaserHostile",
        };
        var turrets = new EntityUid[turretIds.Length];
        var donorPetId = prototypes.EnumeratePrototypes<DonorPetPrototype>().First().Pet.Id;
        EntityUid human = default;
        EntityUid hostile = default;
        EntityUid donorPet = default;
        EntityUid donorPetMarker = default;
        EntityUid petsNt = default;
        EntityUid corgi = default;

        await server.WaitPost(() =>
        {
            for (var i = 0; i < turretIds.Length; i++)
                turrets[i] = entMan.SpawnEntity(turretIds[i], map.GridCoords);

            human = entMan.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0, 1)));
            hostile = entMan.SpawnEntity("MobXeno", map.GridCoords.Offset(new Vector2(1, 1)));
            donorPet = entMan.SpawnEntity(donorPetId, map.GridCoords.Offset(new Vector2(2, 1)));
            petsNt = entMan.SpawnEntity("MobCatRuntime", map.GridCoords.Offset(new Vector2(3, 1)));
            donorPetMarker = entMan.SpawnEntity("MobXeno", map.GridCoords.Offset(new Vector2(4, 1)));
            entMan.AddComponent<DonorPetComponent>(donorPetMarker);
            corgi = entMan.SpawnEntity("MobCorgiIan", map.GridCoords.Offset(new Vector2(0, 2)));
        });

        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<DonorPetComponent>(donorPet), Is.True);
            Assert.That(entMan.GetComponent<NpcFactionMemberComponent>(petsNt).Factions,
                Does.Contain(new ProtoId<NpcFactionPrototype>("PetsNT")));
            Assert.That(entMan.GetComponent<NpcFactionMemberComponent>(donorPetMarker).Factions,
                Does.Not.Contain(new ProtoId<NpcFactionPrototype>("PetsNT")));

            for (var i = 0; i < turretIds.Length; i++)
            {
                var id = turretIds[i];
                var turret = turrets[i];
                Assert.That(entMan.HasComponent<TurretTargetSettingsComponent>(turret), Is.True,
                    $"{id} must have TurretTargetSettings");

                var settings = entMan.GetComponent<TurretTargetSettingsComponent>(turret);
                var ent = new Entity<TurretTargetSettingsComponent>(turret, settings);

                Assert.That(targeting.EntityIsTargetForTurret(ent, donorPet), Is.False,
                    $"{id} must not target a donor pet");
                Assert.That(targeting.EntityIsTargetForTurret(ent, donorPetMarker), Is.False,
                    $"{id} must not target a DonorPetComponent holder");
                Assert.That(targeting.EntityIsTargetForTurret(ent, petsNt), Is.False,
                    $"{id} must not target a PetsNT mob");
                Assert.That(targeting.EntityIsTargetForTurret(ent, corgi), Is.False,
                    $"{id} must not target a neutral station pet");
                Assert.That(targeting.EntityIsTargetForTurret(ent, human), Is.True,
                    $"{id} must still target crew");
                Assert.That(targeting.EntityIsTargetForTurret(ent, hostile), Is.True,
                    $"{id} must still target hostile mobs");
            }
        });

        await server.WaitPost(() =>
        {
            foreach (var turret in turrets)
                entMan.DeleteEntity(turret);
            entMan.DeleteEntity(human);
            entMan.DeleteEntity(hostile);
            entMan.DeleteEntity(donorPet);
            entMan.DeleteEntity(donorPetMarker);
            entMan.DeleteEntity(petsNt);
            entMan.DeleteEntity(corgi);
        });

        await pair.CleanReturnAsync();
    }
}
