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
    public async Task ShellsHitOwnGridStructuresAndPeopleAndPassOwnHull()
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
        EntityUid foreignConsole = default;

        await server.WaitPost(() =>
        {
            for (var x = -4; x <= 5; x++)
            {
                for (var y = 0; y <= 8; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), map.Tile.Tile);
            }

            var launchGrid = entMan.GetNetEntity(map.Grid.Owner);

            // Console on the launch grid.
            ownConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, 2.5f, 0.5f));
            SpawnShell(entMan, physics, launchGrid, new EntityCoordinates(map.Grid.Owner, -2.5f, 0.5f));

            // Standing person on the launch grid.
            ownMob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, 2.5f, 2.5f));
            SpawnShell(entMan, physics, launchGrid, new EntityCoordinates(map.Grid.Owner, -2.5f, 2.5f));

            // Own hull wall must not stop the shell; the console behind it still takes the hit.
            hullWall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(map.Grid.Owner, 0.5f, 4.5f));
            hullConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(map.Grid.Owner, 2.5f, 4.5f));
            SpawnShell(entMan, physics, launchGrid, new EntityCoordinates(map.Grid.Owner, -2.5f, 4.5f));

            // Console on another grid.
            var foreignGrid = maps.CreateGridEntity(map.MapId);
            for (var x = -4; x <= 5; x++)
            {
                for (var y = 0; y <= 2; y++)
                    maps.SetTile(foreignGrid, new Vector2i(x, y), map.Tile.Tile);
            }
            xform.SetWorldPosition(foreignGrid.Owner, new Vector2(20f, 0f));
            foreignConsole = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(foreignGrid.Owner, 0.5f, 0.5f));
            SpawnShell(entMan, physics, launchGrid, new EntityCoordinates(foreignGrid.Owner, -2.5f, 0.5f));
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
                Assert.That(entMan.GetComponent<DamageableComponent>(hullWall).TotalDamage.Float(), Is.EqualTo(0f),
                    "the firing hull wall must still let deck gun shells pass");
                Assert.That(entMan.GetComponent<DamageableComponent>(hullConsole).TotalDamage.Float(), Is.GreaterThan(0f),
                    "a shell passing over the firing hull must still hit a console behind it");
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
        NetEntity launchGrid = default;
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
            var turretGrid = entMan.GetComponent<TransformComponent>(turret).GridUid;
            Assert.That(turretGrid, Is.Not.Null, "the turret must stand on a grid");
            launchGrid = entMan.GetNetEntity(turretGrid.Value);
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
                Assert.That(entMan.GetComponent<ShipWeaponProjectileComponent>(shell).LaunchGrid, Is.EqualTo(launchGrid),
                    "the shell must remember its launch grid");
                Assert.That(xform.GetWorldPosition(shell).X, Is.GreaterThan(turretPosition.X + 1f),
                    "the shell must leave the turret outward");
                Assert.That(entMan.GetComponent<DamageableComponent>(turret).TotalDamage.Float(), Is.EqualTo(0f),
                    "the turret must not damage itself");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnShell(IEntityManager entMan, SharedPhysicsSystem physics, NetEntity launchGrid, EntityCoordinates coords)
    {
        var shell = entMan.SpawnEntity("BulletShuttleMachineGun", coords);
        var shellComp = entMan.GetComponent<ShipWeaponProjectileComponent>(shell);
        shellComp.LaunchGrid = launchGrid;
        entMan.Dirty(shell, shellComp);
        physics.SetLinearVelocity(shell, Vector2.UnitX * ShellSpeed, body: entMan.GetComponent<PhysicsComponent>(shell));
        return shell;
    }
}
