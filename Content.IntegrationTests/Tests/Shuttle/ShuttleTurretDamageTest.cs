// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared.Damage.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Shuttle;

[TestFixture]
public sealed class ShuttleTurretDamageTest
{
    [Test]
    public async Task DirectShipWeaponDamagePassesShuttleWall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var map = await pair.CreateTestMap();

        var families = new (string Base, string Mk2, string Mk3, float WallDamage)[]
        {
            ("BulletShuttleMachineGun", "BulletShuttleMachineGunMk2", "BulletShuttleMachineGunMk3", 18f),
            ("BulletShuttleLaser", "BulletShuttleLaserMk2", "BulletShuttleLaserMk3", 21.25f),
            ("BulletShuttleIon", "BulletShuttleIonMk2", "BulletShuttleIonMk3", 87.5f),
            ("BulletShuttleAutocannon", "BulletShuttleAutocannonMk2", "BulletShuttleAutocannonMk3", 45f),
        };

        var lane = 0;
        async Task<float> HitAsync(string targetProto, string projectileProto)
        {
            var y = 0.5f + lane++ * 2f;
            EntityUid target = default;
            await server.WaitPost(() =>
            {
                target = entMan.SpawnEntity(targetProto, map.GridCoords.Offset(new Vector2(0.5f, y)));
                // Spawn the shell directly so LaunchGrid stays null: as for a shot from another grid,
                // it must collide with this hull grid instead of ignoring it.
                var shell = entMan.SpawnEntity(projectileProto, map.GridCoords.Offset(new Vector2(-2.5f, y)));
                physics.SetLinearVelocity(shell, Vector2.UnitX * 15f, body: entMan.GetComponent<PhysicsComponent>(shell));
            });

            await server.WaitRunTicks(12);

            var damage = 0f;
            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.EntityExists(target), Is.True, $"{targetProto} must survive one {projectileProto} hit");
                damage = entMan.GetComponent<DamageableComponent>(target).TotalDamage.Float();
            });
            return damage;
        }

        foreach (var family in families)
        {
            var shuttleDamage = await HitAsync("WallShuttle", family.Base);
            var solidDamage = await HitAsync("WallSolid", family.Base);

            Assert.Multiple(() =>
            {
                Assert.That(shuttleDamage, Is.EqualTo(family.WallDamage).Within(0.01f),
                    $"{family.Base} direct damage on WallShuttle");
                Assert.That(solidDamage, Is.GreaterThan(0f), $"{family.Base} control damage on WallSolid");
            });

            var mk2Damage = await HitAsync("WallShuttle", family.Mk2);
            var mk3Damage = await HitAsync("WallShuttle", family.Mk3);

            Assert.Multiple(() =>
            {
                Assert.That(mk2Damage, Is.GreaterThan(shuttleDamage), $"{family.Mk2} must deal more than Mk I");
                Assert.That(mk3Damage, Is.GreaterThan(mk2Damage), $"{family.Mk3} must deal more than Mk II");
            });
        }

        await pair.CleanReturnAsync();
    }
}
