// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared._Mono.SpaceArtillery;
using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class ShipShellCollisionTest
{
    private const float ShellSpeed = 15f;
    private const int TravelTicks = 20;

    [Test]
    public async Task ShellsHitOwnGridStructuresPeopleAndHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();

        EntityUid ownConsole = default;
        EntityUid ownMob = default;
        EntityUid hullWall = default;
        EntityUid hullConsole = default;
        EntityUid hullWindow = default;
        EntityUid windowConsole = default;
        EntityUid foreignConsole = default;

        await server.WaitPost(() =>
        {
            for (var x = -4; x <= 5; x++)
            {
                for (var y = 0; y <= 8; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            // Console on the launch grid.
            ownConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, 2.5f, 0.5f));
            SpawnShell(entMan, physics, new EntityCoordinates(map.Grid.Owner, -2.5f, 0.5f));

            // Standing person on the launch grid.
            ownMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, 2.5f, 2.5f));
            SpawnShell(entMan, physics, new EntityCoordinates(map.Grid.Owner, -2.5f, 2.5f));

            // Own hull wall stops the shell; the console behind it stays intact.
            hullWall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(map.Grid.Owner, 0.5f, 4.5f));
            hullConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, 2.5f, 4.5f));
            SpawnShell(entMan, physics, new EntityCoordinates(map.Grid.Owner, -2.5f, 4.5f));

            // Own hull window stops the shell too.
            hullWindow = entMan.SpawnEntity("ShuttleWindow", new EntityCoordinates(map.Grid.Owner, 0.5f, 6.5f));
            windowConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, 2.5f, 6.5f));
            SpawnShell(entMan, physics, new EntityCoordinates(map.Grid.Owner, -2.5f, 6.5f));

            // Console on another grid.
            var foreignGrid = maps.CreateGridEntity(map.MapId);
            for (var x = -4; x <= 5; x++)
            {
                for (var y = 0; y <= 2; y++)
                    maps.SetTile(foreignGrid, new Vector2i(x, y), map.Tile.Tile);
            }
            xform.SetWorldPosition(foreignGrid.Owner, new Vector2(20f, 0f));
            foreignConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(foreignGrid.Owner, 0.5f, 0.5f));
            SpawnShell(entMan, physics, new EntityCoordinates(foreignGrid.Owner, -2.5f, 0.5f));
        });

        await server.WaitRunTicks(TravelTicks);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<DamageableComponent>(ownConsole).TotalDamage.Float(), Is.GreaterThan(0f),
                    "a shell on its own launch grid must damage a console instead of passing through");
                Assert.That(entMan.GetComponent<DamageableComponent>(ownMob).TotalDamage.Float(), Is.GreaterThan(0f),
                    "a shell on its own launch grid must damage a standing person instead of passing through");
                Assert.That(entMan.GetComponent<DamageableComponent>(hullWall).TotalDamage.Float(), Is.GreaterThan(0f),
                    "an own hull wall must take the hit instead of letting the shell pass");
                Assert.That(entMan.GetComponent<DamageableComponent>(hullConsole).TotalDamage.Float(), Is.EqualTo(0f),
                    "a console behind an own hull wall must be shielded from the shell");
                Assert.That(entMan.GetComponent<DamageableComponent>(hullWindow).TotalDamage.Float(), Is.GreaterThan(0f),
                    "an own hull window must take the hit instead of letting the shell pass");
                Assert.That(entMan.GetComponent<DamageableComponent>(windowConsole).TotalDamage.Float(), Is.EqualTo(0f),
                    "a console behind an own hull window must be shielded from the shell");
                Assert.That(entMan.GetComponent<DamageableComponent>(foreignConsole).TotalDamage.Float(), Is.GreaterThan(0f),
                    "a shell must still damage a console on another grid");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TurretShotLeavesItsOwnTurret()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var xform = server.System<SharedTransformSystem>();
        var guns = server.System<GunSystem>();

        EntityUid turret = default;
        EntityUid shell = default;
        Vector2 turretPosition = default;
        var fired = false;
        var ammoBefore = 0;
        var ammoAfter = 0;

        await server.WaitPost(() =>
        {
            turret = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var beforeShells = new HashSet<EntityUid>();
            var beforeQuery = entMan.EntityQueryEnumerator<ShipWeaponProjectileComponent>();
            while (beforeQuery.MoveNext(out var uid, out _))
                beforeShells.Add(uid);

            var gun = entMan.GetComponent<GunComponent>(turret);
            ammoBefore = guns.GetAmmoCount(turret);
            turretPosition = xform.GetWorldPosition(turret);
            fired = guns.AttemptShoot(turret, (turret, gun), new EntityCoordinates(map.Grid.Owner, 20.5f, 0.5f));
            ammoAfter = guns.GetAmmoCount(turret);

            var afterQuery = entMan.EntityQueryEnumerator<ShipWeaponProjectileComponent>();
            while (afterQuery.MoveNext(out var uid, out _))
            {
                if (!beforeShells.Contains(uid))
                    shell = uid;
            }
        });

        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(fired, Is.True, "a loaded shuttle turret must fire");
            Assert.That(shell, Is.Not.EqualTo(default(EntityUid)), "the turret must launch a shell");
            if (!entMan.EntityExists(shell))
            {
                Assert.Fail("the shell must not hit the turret that fired it");
                return;
            }

            Assert.Multiple(() =>
            {
                Assert.That(ammoAfter, Is.LessThan(ammoBefore), "firing must spend a round");
                Assert.That(xform.GetWorldPosition(shell).X, Is.GreaterThan(turretPosition.X + 1f),
                    "the shell must leave the turret outward");
                Assert.That(entMan.GetComponent<DamageableComponent>(turret).TotalDamage.Float(), Is.EqualTo(0f),
                    "the turret must not damage itself");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnShell(IEntityManager entMan, SharedPhysicsSystem physics, EntityCoordinates coords)
    {
        var shell = entMan.SpawnEntity("BulletShuttleMachineGun", coords);
        physics.SetLinearVelocity(shell, Vector2.UnitX * ShellSpeed, body: entMan.GetComponent<PhysicsComponent>(shell));
        return shell;
    }
}
