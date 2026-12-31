// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server._NF.Vehicle.EntitySystems;
using Content.Shared._NF.Vehicle.Components;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._NF;

[TestFixture]
public sealed class HoverbikeUpgradeTest
{
    [Test]
    public async Task HoverbikePartsAndSpeedUpgradeWork()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var container = server.System<SharedContainerSystem>();
        var upgradeSystem = server.System<VehicleUpgradeSystem>();
        var mover = server.System<SharedMoverController>();
        var hands = server.System<SharedHandsSystem>();
        var xforms = server.System<SharedTransformSystem>();
        Entity<InputMoverComponent> input = default;
        PhysicsComponent body = default!;
        EntityUid rider = default;

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            maps.SetTile(grid, gridComp, new Vector2i(0, 0), map.Tile.Tile);
            var coords = new EntityCoordinates(grid, 0.5f, 0.5f);

            var bike = entMan.SpawnEntity("NFVehicleHoverbikeKeys", coords);
            var upgrade = entMan.GetComponent<VehicleUpgradeComponent>(bike);
            var move = entMan.GetComponent<MovementSpeedModifierComponent>(bike);
            var keySlot = entMan.GetComponent<ItemSlotsComponent>(bike).Slots["key_slot"];

            Assert.Multiple(() =>
            {
                Assert.That(keySlot.Item, Is.Not.Null, "hoverbike with key suffix must have a slotted key");
                Assert.That(upgrade.PartContainer, Is.Not.Null);
                Assert.That(upgrade.PartContainer.ContainedEntities.Count, Is.EqualTo(8));
                Assert.That(upgrade.CurrentSpeedModifier, Is.EqualTo(1f));
                Assert.That(move.SprintSpeedModifier, Is.EqualTo(1f));
            });

            // Swap all basic capacitors for advanced (tier 2) ones.
            foreach (var part in upgrade.PartContainer.ContainedEntities.ToArray())
            {
                container.RemoveEntity(bike, part);
                entMan.QueueDeleteEntity(part);
                var advanced = entMan.SpawnEntity("AdvancedCapacitorStockPart", coords);
                Assert.That(container.Insert(advanced, upgrade.PartContainer, force: true), Is.True);
            }

            upgradeSystem.UpdateParts((bike, upgrade));

            Assert.Multiple(() =>
            {
                Assert.That(upgrade.CurrentSpeedModifier, Is.EqualTo(1.35f).Within(0.001f));
                Assert.That(move.SprintSpeedModifier, Is.EqualTo(1.35f).Within(0.001f));
            });

            rider = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(server.System<SharedBuckleSystem>().TryBuckle(rider, rider, bike), Is.True);
            Assert.That(entMan.GetComponent<RelayInputMoverComponent>(rider).RelayEntity, Is.EqualTo(bike));
            var riderHands = entMan.GetComponent<HandsComponent>(rider);
            Assert.That(hands.GetEmptyHandCount(rider), Is.EqualTo(riderHands.Hands.Count),
                "riding a hoverbike must not occupy the riders hands");
            input = (bike, entMan.GetComponent<InputMoverComponent>(bike));
            body = entMan.GetComponent<PhysicsComponent>(bike);
            mover.SetVelocityDirection(input, Direction.East, 0, true);
        });

        await pair.RunTicksSync(1);
        await server.WaitAssertion(() => Assert.That(body.LinearVelocity.X, Is.InRange(0.1f, 5f)));
        await pair.RunTicksSync(60);
        await server.WaitAssertion(() =>
        {
            var bikeXform = entMan.GetComponent<TransformComponent>(input.Owner);
            var riderMover = entMan.GetComponent<InputMoverComponent>(rider);
            var bikeMover = entMan.GetComponent<InputMoverComponent>(input.Owner);
            Assert.Multiple(() =>
            {
                Assert.That(bikeXform.GridUid, Is.Null);
                Assert.That(body.LinearVelocity.X, Is.EqualTo(8f * 1.35f).Within(0.15f));
                Assert.That(riderMover.RelativeEntity, Is.EqualTo(bikeXform.MapUid),
                    "A rider leaving the grid in space must switch their relative entity to the map.");
                Assert.That(bikeMover.RelativeEntity, Is.EqualTo(riderMover.RelativeEntity),
                    "The relay target must inherit the rider's relative entity.");
            });
            mover.SetVelocityDirection(input, Direction.East, 0, false);
            mover.SetVelocityDirection(input, Direction.North, 0, true);
        });

        await pair.RunTicksSync(12);
        await server.WaitAssertion(() =>
        {
            Assert.That(body.LinearVelocity.Y, Is.GreaterThan(body.LinearVelocity.X));
            Assert.That(body.LinearVelocity.Length(), Is.LessThanOrEqualTo(8f * 1.35f));
            mover.SetSprinting(input, 0, true);
        });
        await pair.RunTicksSync(24);
        await server.WaitAssertion(() =>
        {
            Assert.That(body.LinearVelocity.Y, Is.EqualTo(2.5f * 1.35f).Within(0.1f));
            mover.SetVelocityDirection(input, Direction.North, 0, false);
        });
        await pair.RunTicksSync(24);
        await server.WaitAssertion(() => Assert.That(body.LinearVelocity, Is.EqualTo(Vector2.Zero)));

        // Ride onto a rotated grid: relative entity/rotation and movement must follow that grid.
        await server.WaitAssertion(() =>
        {
            var rotatedGrid = maps.CreateGridEntity(map.MapId);
            maps.SetTile(rotatedGrid.Owner, rotatedGrid.Comp, Vector2i.Zero, map.Tile.Tile);
            xforms.SetWorldRotation(rotatedGrid.Owner, Angle.FromDegrees(90));
            xforms.SetCoordinates(input.Owner, new EntityCoordinates(rotatedGrid.Owner, 0.5f, 0.5f));
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            var riderMover = entMan.GetComponent<InputMoverComponent>(rider);
            var bikeMover = entMan.GetComponent<InputMoverComponent>(input.Owner);
            var rotatedGrid = entMan.GetComponent<TransformComponent>(input.Owner).GridUid;
            Assert.Multiple(() =>
            {
                Assert.That(rotatedGrid, Is.Not.Null, "bike must be on the rotated grid");
                Assert.That(riderMover.RelativeEntity, Is.EqualTo(rotatedGrid),
                    "A rider entering a rotated grid must switch their relative entity to it.");
                Assert.That(bikeMover.RelativeEntity, Is.EqualTo(rotatedGrid),
                    "The relay target must follow the rider onto the rotated grid.");
                Assert.That(mover.GetParentGridAngle(riderMover).Theta, Is.EqualTo(0d).Within(0.01),
                    "Entering a rotated grid must keep the camera's world angle unchanged.");
            });
            // Align the camera to the rotated grid: zero relative rotation means grid-aligned axes.
            riderMover.RelativeRotation = Angle.Zero;
            riderMover.TargetRelativeRotation = Angle.Zero;
        });
        await pair.RunTicksSync(1);
        await server.WaitAssertion(() =>
        {
            var riderMover = entMan.GetComponent<InputMoverComponent>(rider);
            Assert.That(mover.GetParentGridAngle(riderMover).Theta, Is.EqualTo(Angle.FromDegrees(90).Theta).Within(0.01),
                "With zero relative rotation the camera must be aligned to the rotated grid.");
            mover.SetSprinting(input, 0, false);
            mover.SetVelocityDirection(input, Direction.East, 0, true);
        });
        await pair.RunTicksSync(30);
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(body.LinearVelocity.Y, Is.GreaterThan(5f),
                    "East on a grid rotated 90 degrees must move the bike north in world coordinates.");
                Assert.That(Math.Abs(body.LinearVelocity.X), Is.LessThan(0.5f),
                    "Movement must stay aligned to the rotated grid.");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShootingDoesNotUnbuckleAndMeleeSkipsBike()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
        var guns = server.System<Content.Server.Weapons.Ranged.Systems.GunSystem>();
        var xforms = server.System<SharedTransformSystem>();
        var melee = server.System<Content.Server.Weapons.Melee.MeleeWeaponSystem>();

        EntityUid bike = default;
        EntityUid rider = default;
        EntityUid gun = default;
        GunComponent gunComp = default!;

        await server.WaitAssertion(() =>
        {
            bike = entMan.SpawnEntity("NFVehicleHoverbikeKeys", coords);
            rider = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<MovementIgnoreGravityComponent>(rider).Weightless = true;

            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(rider, rider, bike), Is.True);

            gun = entMan.SpawnEntity("MiniShuttleMachineGun", coords.Offset(new Vector2(2f, 0f)));
            Assert.That(entMan.GetComponent<GunComponent>(gun).ProjectileSpeedModified, Is.GreaterThan(0f));
            gunComp = entMan.GetComponent<GunComponent>(gun);
        });
        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            var fired = guns.AttemptShoot(rider, (gun, gunComp), coords.Offset(new Vector2(0f, 25f)));
            Assert.That(fired, Is.True, "shot must succeed");

            var arc = melee.ArcRayCast(xforms.GetWorldPosition(rider), Angle.Zero, Angle.FromDegrees(360), 2f,
                xforms.GetMapId(coords), rider);
            Assert.That(arc.Contains(bike), Is.False, "melee arc must skip hoverbikes");

            var crowbar = entMan.SpawnEntity("Crowbar", coords);
            var meleeComp = entMan.GetComponent<MeleeWeaponComponent>(crowbar);
            var bikeDamage = entMan.GetComponent<DamageableComponent>(bike).TotalDamage;
            melee.DoLightAttack(rider,
                new LightAttackEvent(entMan.GetNetEntity(bike), entMan.GetNetEntity(crowbar), entMan.GetNetCoordinates(coords)),
                crowbar, meleeComp, null);
            Assert.That(entMan.GetComponent<DamageableComponent>(bike).TotalDamage, Is.EqualTo(bikeDamage),
                "pilot melee must not damage their own hoverbike");

            var bystander = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0f, 1.0f)));
            melee.DoLightAttack(bystander,
                new LightAttackEvent(entMan.GetNetEntity(bike), entMan.GetNetEntity(crowbar), entMan.GetNetCoordinates(coords)),
                crowbar, meleeComp, null);
            Assert.That(entMan.GetComponent<DamageableComponent>(bike).TotalDamage, Is.GreaterThan(bikeDamage),
                "other players must still be able to melee damage the hoverbike");
        });
        await pair.RunTicksSync(15);

        await server.WaitAssertion(() =>
        {
            var buckle = entMan.GetComponent<BuckleComponent>(rider);
            Assert.That(buckle.BuckledTo, Is.EqualTo(bike), "recoil in zero-g must not unbuckle the rider from the hoverbike");
            Assert.That(gunComp.NextFire, Is.GreaterThan(TimeSpan.Zero));
        });

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var gridComp = entMan.GetComponent<MapGridComponent>(map.Grid.Owner);
            for (var x = -2; x <= 2; x++)
            for (var y = -12; y <= 2; y++)
                maps.SetTile(map.Grid.Owner, gridComp, new Vector2i(x, y), map.Tile.Tile);

            // Shoot south (-Y): the earlier turret gun and bystander are east and north of the bike.
            var hsTarget = entMan.SpawnEntity("TargetHuman", coords.Offset(new Vector2(0f, -5f)));
            var hsTargetDamage = entMan.GetComponent<DamageableComponent>(hsTarget).TotalDamage;
            var bikeDamage = entMan.GetComponent<DamageableComponent>(bike).TotalDamage;
            var riderDamage = entMan.GetComponent<DamageableComponent>(rider).TotalDamage;

            var laser = entMan.SpawnEntity("RedLaser", coords);
            var trace = new HitscanTraceEvent
            {
                FromCoordinates = coords,
                ShotDirection = new Vector2(0f, -1f),
                Gun = gun,
                Shooter = rider,
            };
            entMan.EventBus.RaiseLocalEvent(laser, ref trace);

            Assert.That(entMan.GetComponent<DamageableComponent>(bike).TotalDamage, Is.EqualTo(bikeDamage),
                "hitscan from rider must not hit their own hoverbike");
            Assert.That(entMan.GetComponent<DamageableComponent>(rider).TotalDamage, Is.EqualTo(riderDamage),
                "hitscan from rider must not hit the rider");
            Assert.That(entMan.GetComponent<DamageableComponent>(hsTarget).TotalDamage, Is.GreaterThan(hsTargetDamage),
                "hitscan from rider must reach target behind the hoverbike");

            entMan.QueueDeleteEntity(hsTarget);
        });
        await pair.RunTicksSync(2);

        var bikeHpBefore = FixedPoint2.Zero;
        var targetHpBefore = FixedPoint2.Zero;
        EntityUid bulletTarget = default;

        await server.WaitAssertion(() =>
        {
            bikeHpBefore = entMan.GetComponent<DamageableComponent>(bike).TotalDamage;
            var revolver = entMan.SpawnEntity("WeaponRevolverInspector", coords);
            var revolverComp = entMan.GetComponent<GunComponent>(revolver);
            bulletTarget = entMan.SpawnEntity("TargetHuman", coords.Offset(new Vector2(0f, -6f)));
            targetHpBefore = entMan.GetComponent<DamageableComponent>(bulletTarget).TotalDamage;

            Assert.That(guns.AttemptShoot(rider, (revolver, revolverComp), coords.Offset(new Vector2(0f, -20f))),
                Is.True, "revolver shot from hoverbike must succeed");
        });
        await pair.RunTicksSync(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DamageableComponent>(bike).TotalDamage, Is.EqualTo(bikeHpBefore),
                "projectiles from rider must not damage their own hoverbike");
            Assert.That(entMan.GetComponent<DamageableComponent>(bulletTarget).TotalDamage, Is.GreaterThan(targetHpBefore),
                "projectiles from rider must pass through the bike and hit targets behind it");
            Assert.That(entMan.GetComponent<BuckleComponent>(rider).BuckledTo, Is.EqualTo(bike));
        });

        await pair.CleanReturnAsync();
    }
}
