// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Misc;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Weapons;

[TestFixture]
public sealed class GrapplingGunRopeTest
{
    [Test]
    public async Task RopeSnapsWhenStretchedTooFar()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var transform = server.System<SharedTransformSystem>();
        var joints = server.System<SharedJointSystem>();
        var hands = server.System<SharedHandsSystem>();
        var grapplingSystem = server.System<SharedGrapplingGunSystem>();

        EntityUid player = default;
        EntityUid hook = default;
        EntityUid gun = default;
        Vector2 movedPos = default;

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            for (var x = -2; x <= 12; x++)
            {
                for (var y = 0; y <= 4; y++)
                {
                    maps.SetTile(grid, gridComp, new Vector2i(x, y), map.Tile.Tile);
                }
            }

            var coords = new EntityCoordinates(grid, 0.5f, 0.5f);
            player = entMan.SpawnEntity("MobHuman", coords);
            gun = entMan.SpawnEntity("WeaponGrapplingGun", coords);
            Assert.That(hands.TryPickupAnyHand(player, gun), Is.True);

            var gunComp = entMan.GetComponent<GrapplingGunComponent>(gun);
            hook = entMan.SpawnEntity("GrapplingHook", new EntityCoordinates(grid, 4.5f, 0.5f));
            gunComp.Projectile = hook;

            var joint = joints.CreateDistanceJoint(hook, gun, id: SharedGrapplingGunSystem.GrapplingJoint);
            joint.MaxLength = joint.Length + gunComp.RopeMargin;
            joint.MinLength = 1f;
            joint.Stiffness = 1f;
            Assert.That(joint.Length, Is.GreaterThan(3f));

            // Simulate being carried far past the rope's maximum length, e.g. by a vehicle or teleport.
            movedPos = transform.GetWorldPosition(player) + new Vector2(10f, 0f);
            transform.SetCoordinates(player, new EntityCoordinates(grid, movedPos));
        });

        await pair.RunTicksSync(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<GrapplingGunComponent>(gun).Projectile, Is.Null,
                "Overstretched rope should detach the grappling hook.");
            Assert.That(entMan.EntityExists(hook), Is.False,
                "Detached grappling hook should be deleted.");
            Assert.That(grapplingSystem.IsEntityHooked(player), Is.False,
                "Player should no longer be hooked.");
            Assert.That(transform.GetWorldPosition(player).X, Is.EqualTo(movedPos.X).Within(0.5f),
                "Player should not be pulled back to the hook after the rope snaps.");
        });

        await pair.CleanReturnAsync();
    }
}
