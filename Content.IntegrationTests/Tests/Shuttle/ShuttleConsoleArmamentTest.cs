// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Client.Shuttles.UI;
using Content.Server.Materials;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Movement.Components;
using Content.Shared.Power.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Events;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Construction.Components;
using Content.Shared._Goobstation.Wizard.Projectiles;
using Content.Shared._Mono.SpaceArtillery;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests.Shuttle;

/// <summary>
/// The shuttle console combat mode locks a target, turns the battery and fires every mounted gun.
/// </summary>
[TestFixture]
[TestOf(typeof(ShuttleConsoleSystem))]
public sealed class ShuttleConsoleArmamentTest
{
    private static readonly ProtoId<TagPrototype> CanPilotTag = "CanPilot";

    [Test]
    public async Task CombatModeTracksAndFiresAllGuns()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid machineGun = default;
        EntityUid laser = default;
        EntityUid autocannon = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            // Keep the guns off each other's line of fire: own guns on the line stop shells.
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, -0.5f));
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(attacker, -0.5f, 0.5f));
            // A helm on the target grid keeps this scenario close to real shuttles.
            entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(target, 0.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 1.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(ui.IsUiOpen(console, ShuttleConsoleUiKey.Key, actor), Is.True, "console UI must be open for its pilot");
            Assert.That(entMan.GetComponent<ShuttleComponent>(target).Enabled, Is.True);
            Assert.That(entMan.GetComponent<PhysicsComponent>(target).BodyType, Is.EqualTo(Robust.Shared.Physics.BodyType.Dynamic));

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True, "target lock must be created");
            Assert.That(order!.Target, Is.EqualTo(target));
            Assert.That(order.Fire, Is.False);
            Assert.That(order.Guns, Is.EqualTo(2), "both mapped guns should be counted automatically");
        });

        // A gun installed after the lock must join the salvo without any device link.
        await server.WaitPost(() =>
        {
            autocannon = entMan.SpawnEntity("MiniShuttleAutocannon", new EntityCoordinates(attacker, 0.5f, -1.5f));
        });
        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.Guns, Is.EqualTo(3), "newly installed gun must auto-connect");
            Assert.That(order.Fire, Is.False);

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.Fire, Is.True);
            Assert.That(order.Guns, Is.EqualTo(3));

            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.GreaterThan(TimeSpan.Zero), "machine gun must be firing");
            Assert.That(entMan.GetComponent<GunComponent>(laser).NextFire, Is.GreaterThan(TimeSpan.Zero), "laser gun must be firing");
            Assert.That(entMan.GetComponent<GunComponent>(autocannon).NextFire, Is.GreaterThan(TimeSpan.Zero), "auto-connected gun must be firing");
            Assert.That(entMan.TryGetComponent<GunComponent>(target, out _), Is.False);

            Assert.That(appearance.TryGetData<float>(machineGun, ShuttleTurretVisuals.Bearing, out var bearing), Is.True);
            Assert.That(Math.Abs(bearing - MathF.PI / 2), Is.LessThan(0.35f), "barrel should turn toward the target");

            var shells = 0;
            var query = entMan.EntityQueryEnumerator<ShipWeaponProjectileComponent>();
            while (query.MoveNext(out _))
                shells++;
            Assert.That(shells, Is.GreaterThan(0), "guns must launch projectiles");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.Fire, Is.False);
        });

        var machineNext = TimeSpan.Zero;
        var laserNext = TimeSpan.Zero;
        var autocannonNext = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            machineNext = entMan.GetComponent<GunComponent>(machineGun).NextFire;
            laserNext = entMan.GetComponent<GunComponent>(laser).NextFire;
            autocannonNext = entMan.GetComponent<GunComponent>(autocannon).NextFire;
        });
        await server.WaitRunTicks(25);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.EqualTo(machineNext), "cease fire must stop machine gun");
            Assert.That(entMan.GetComponent<GunComponent>(laser).NextFire, Is.EqualTo(laserNext), "cease fire must stop laser");
            Assert.That(entMan.GetComponent<GunComponent>(autocannon).NextFire, Is.EqualTo(autocannonNext), "cease fire must stop auto-connected gun");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(null, false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.False, "release must clear the target lock");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatDoesNotFireThroughOwnShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid blockedGun = default;
        EntityUid wallBlockedGun = default;
        EntityUid clearGun = default;
        EntityUid ownThruster = default;
        EntityUid ownWall = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -2.5f, 2.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;

            // A thruster in front of the turret would be hit by its shell, so the turret must hold fire.
            ownThruster = entMan.SpawnEntity("Thruster", new EntityCoordinates(attacker, 2.5f, 0.5f));
            blockedGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, 0.5f));

            // Own hull also stops shells, so a turret behind a wall must hold fire.
            ownWall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(attacker, 2.5f, -1.5f));
            wallBlockedGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, -1.5f));

            clearGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, 2.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, -1.5f, 2.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<GunComponent>(clearGun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                    "a turret with a clear own firing line must fire");
                Assert.That(entMan.GetComponent<GunComponent>(blockedGun).NextFire, Is.EqualTo(TimeSpan.Zero),
                    "a turret whose shell would hit its own ship must hold fire");
                Assert.That(entMan.GetComponent<GunComponent>(wallBlockedGun).NextFire, Is.EqualTo(TimeSpan.Zero),
                    "a turret whose shell would hit its own hull wall must hold fire");
                Assert.That(entMan.GetComponent<DamageableComponent>(ownThruster).TotalDamage.Float(), Is.EqualTo(0f),
                    "an own thruster in the firing line must not be damaged by the ship's own gun");
                Assert.That(entMan.GetComponent<DamageableComponent>(ownWall).TotalDamage.Float(), Is.EqualTo(0f),
                    "the ship's own hull wall must not be damaged");
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RailgunOutrangesOtherTurretsAt300Meters()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid railgun = default;
        EntityUid machineGun = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(290f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            railgun = entMan.SpawnEntity("MiniShuttleRailgun", new EntityCoordinates(attacker, 1.5f, 0.5f));
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, -0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 1.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ShuttleTurretComponent>(railgun).Range, Is.EqualTo(300f),
                    "railgun range must be 300 m");
                Assert.That(entMan.GetComponent<ShuttleTurretComponent>(machineGun).Range,
                    Is.EqualTo(ShuttleTurretComponent.DefaultRange), "other turrets keep the default 200 m range");

                var slug = protoMan.Index<EntityPrototype>("BulletShuttleRailgun");
                Assert.That(slug.TryGetComponent<TimedDespawnComponent>(out var despawn, compFact), Is.True,
                    "railgun slug must despawn by lifetime");
                var speed = entMan.GetComponent<GunComponent>(railgun).ProjectileSpeedModified;
                Assert.That(speed * despawn!.Lifetime, Is.GreaterThanOrEqualTo(300f),
                    "railgun slug lifetime must cover the 300 m range");
            });

            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True,
                "railgun must lock a target beyond the default 200 m range");
            Assert.That(order!.Target, Is.EqualTo(target));
            Assert.That(order.Fire, Is.True);
            Assert.That(entMan.GetComponent<GunComponent>(railgun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                "railgun within 300 m must fire");
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.EqualTo(TimeSpan.Zero),
                "short-range turret must not fire at a target beyond its own range");

            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleTargetMessage(null, false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(2);

        // Beyond 300 m even the railgun cannot lock the target.
        await server.WaitPost(() => xform.SetWorldPosition(target, new Vector2(310f, 0f)));
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.False,
                "released target lock must be cleared");
            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.False,
                "target beyond 300 m must not be lockable");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VesselSizeLimitsGunsAndAnchoredGunsSlowTheShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();

        var grid = map.Grid.Owner;
        var gridComp = map.Grid.Comp;

        EntityUid actor = default;
        EntityUid tool = default;
        EntityUid machineGun = default;
        EntityUid laser = default;
        EntityUid autocannon = default;
        EntityUid fourth = default;
        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 7; x++)
            {
                for (var y = 0; y <= 1; y++)
                    maps.SetTile(grid, gridComp, new Vector2i(x, y), map.Tile.Tile);
            }

            entMan.EnsureComponent<ShuttleComponent>(grid).BaseMaxLinearVelocity = 20f;
            var size = entMan.EnsureComponent<VesselSizeComponent>(grid);
            size.Size = VesselSize.Small;

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 0.5f, 0.5f));
            tool = entMan.SpawnEntity("Multitool", new EntityCoordinates(grid, 0.5f, 1.5f));
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(grid, 1.5f, 0.5f));
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(grid, 2.5f, 0.5f));
            autocannon = entMan.SpawnEntity("MiniShuttleAutocannon", new EntityCoordinates(grid, 3.5f, 0.5f));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var shuttle = entMan.GetComponent<ShuttleComponent>(grid);
            Assert.Multiple(() =>
            {
                Assert.That(ShuttleTurretLimit.GetLimit(VesselSize.Micro), Is.EqualTo(2));
                Assert.That(ShuttleTurretLimit.GetLimit(VesselSize.Small), Is.EqualTo(3));
                Assert.That(ShuttleTurretLimit.GetLimit(VesselSize.Medium), Is.EqualTo(5));
                Assert.That(ShuttleTurretLimit.GetLimit(VesselSize.Large), Is.EqualTo(6));
                Assert.That(shuttle.TurretSpeedPenalty, Is.EqualTo(2.25f).Within(0.0001f),
                    "three anchored turrets must sum their speed penalties");
                Assert.That(shuttle.GetMaxLinearVelocity(), Is.EqualTo(17.75f).Within(0.0001f),
                    "effective speed must subtract anchored turret penalties");
            });
        });

        await server.WaitPost(() =>
        {
            fourth = entMan.SpawnEntity("MiniShuttleRocket", new EntityCoordinates(grid, 4.5f, 0.5f));
        });
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var shuttle = entMan.GetComponent<ShuttleComponent>(grid);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(fourth).Anchored, Is.True,
                    "a gun above the vessel limit must stay anchored");
                Assert.That(ShuttleTurretLimit.CountAnchored(grid, entMan), Is.EqualTo(4));
                Assert.That(entMan.GetComponent<ShuttleComponent>(grid).TurretSpeedPenalty,
                    Is.EqualTo(3.75f).Within(0.0001f), "an over-limit gun must still slow the ship");
                Assert.That(shuttle.GetMaxLinearVelocity(), Is.EqualTo(16.25f).Within(0.0001f));
            });

            var active = ShuttleTurretLimit.GetActiveGuns(grid, entMan);
            Assert.That(active, Is.EquivalentTo(new[] { machineGun, laser, autocannon }),
                "only the vessel limit of guns may fire");
            Assert.That(ShuttleTurretLimit.IsGunActive(grid, fourth, entMan), Is.False);
        });

        EntityUid flatpack = default;
        await server.WaitPost(() =>
        {
            // Keep the flatpack's own collider off the tile centre, where the unpacked gun is placed.
            flatpack = entMan.SpawnEntity("MiniShuttleMachineGunFlatpack", new EntityCoordinates(grid, 5.8f, 0.9f));
        });
        await server.WaitAssertion(() =>
        {
            var flatpackCoords = entMan.GetComponent<TransformComponent>(flatpack).Coordinates;
            entMan.EventBus.RaiseLocalEvent(flatpack, new InteractUsingEvent(actor, tool, flatpack, flatpackCoords), true);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.IsQueuedForDeletion(flatpack), Is.True,
                    "a gun flatpack must unpack even above the firing limit");
                Assert.That(ShuttleTurretLimit.CountAnchored(grid, entMan), Is.EqualTo(5));
                Assert.That(entMan.GetComponent<ShuttleComponent>(grid).TurretSpeedPenalty,
                    Is.EqualTo(4.25f).Within(0.0001f), "the unpacked gun must add its speed penalty");
            });
        });

        await server.WaitAssertion(() =>
        {
            xform.Unanchor(machineGun);
            var shuttle = entMan.GetComponent<ShuttleComponent>(grid);
            Assert.Multiple(() =>
            {
                Assert.That(shuttle.TurretSpeedPenalty, Is.EqualTo(3.75f).Within(0.0001f),
                    "unanchoring a turret must remove its speed penalty");
                Assert.That(shuttle.GetMaxLinearVelocity(), Is.EqualTo(16.25f).Within(0.0001f));
            });
        });

        await server.WaitAssertion(() =>
        {
            xform.AnchorEntity(machineGun);
            Assert.That(entMan.GetComponent<TransformComponent>(machineGun).Anchored, Is.True,
                "a gun below the vessel limit must anchor normally");
            Assert.That(entMan.GetComponent<ShuttleComponent>(grid).TurretSpeedPenalty,
                Is.EqualTo(4.25f).Within(0.0001f), "re-anchoring must restore the speed penalty");
            entMan.QueueDeleteEntity(laser);
        });
        await server.WaitRunTicks(2);
        await server.WaitAssertion(() =>
        {
            var shuttle = entMan.GetComponent<ShuttleComponent>(grid);
            Assert.Multiple(() =>
            {
                Assert.That(shuttle.TurretSpeedPenalty, Is.EqualTo(3.5f).Within(0.0001f),
                    "removing a turret must reduce the speed penalty");
                Assert.That(shuttle.GetMaxLinearVelocity(), Is.EqualTo(16.5f).Within(0.0001f));
            });
        });

        // A grid without VesselSizeComponent does not apply the gun limit.
        EntityUid freeGrid = default;
        await server.WaitPost(() =>
        {
            var second = maps.CreateGridEntity(map.MapId);
            freeGrid = second.Owner;
            for (var x = 0; x <= 5; x++)
                maps.SetTile(freeGrid, second.Comp, new Vector2i(x, 0), map.Tile.Tile);
            entMan.EnsureComponent<ShuttleComponent>(freeGrid).BaseMaxLinearVelocity = 20f;
            for (var i = 0; i < 4; i++)
                entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(freeGrid, 0.5f + i, 0.5f));
            entMan.SpawnEntity("MiniShuttleHarpoon", new EntityCoordinates(freeGrid, 4.5f, 0.5f));
        });
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var shuttle = entMan.GetComponent<ShuttleComponent>(freeGrid);
            Assert.Multiple(() =>
            {
                Assert.That(ShuttleTurretLimit.CountAnchored(freeGrid, entMan), Is.EqualTo(5),
                    "grids without a vessel size must not apply the gun limit");
                Assert.That(ShuttleTurretLimit.GetActiveGuns(freeGrid, entMan).Count, Is.EqualTo(5),
                    "grids without a vessel size must not limit firing guns");
                Assert.That(shuttle.TurretSpeedPenalty, Is.EqualTo(2.5f).Within(0.0001f),
                    "four machine guns and a harpoon must sum their speed penalties");
                Assert.That(shuttle.GetMaxLinearVelocity(), Is.EqualTo(17.5f).Within(0.0001f));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverLimitGunsDoNotFire()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var guns = server.System<GunSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid machineGun = default;
        EntityUid laser = default;
        EntityUid autocannon = default;
        EntityUid rocket = default;
        EntityUid harpoon = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            var size = entMan.EnsureComponent<VesselSizeComponent>(attacker);
            size.Size = VesselSize.Small;

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;

            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, -0.5f));
            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(attacker, -0.5f, 0.5f));
            autocannon = entMan.SpawnEntity("MiniShuttleAutocannon", new EntityCoordinates(attacker, 0.5f, -1.5f));
            // The Small limit is 3: the rocket and harpoon are installed but must not fire.
            rocket = entMan.SpawnEntity("MiniShuttleRocket", new EntityCoordinates(attacker, 0.5f, 1.5f));
            harpoon = entMan.SpawnEntity("MiniShuttleHarpoon", new EntityCoordinates(attacker, -1.5f, -1.5f));
            entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(target, 0.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, -0.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True,
                "target lock must be created");
            Assert.That(order!.Guns, Is.EqualTo(3), "the console must count only the guns allowed to fire");
            Assert.That(ShuttleTurretLimit.IsGunActive(attacker, rocket, entMan), Is.False);
            Assert.That(ShuttleTurretLimit.IsGunActive(attacker, harpoon, entMan), Is.False);

            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                    "machine gun must fire");
                Assert.That(entMan.GetComponent<GunComponent>(laser).NextFire, Is.GreaterThan(TimeSpan.Zero),
                    "laser must fire");
                Assert.That(entMan.GetComponent<GunComponent>(autocannon).NextFire, Is.GreaterThan(TimeSpan.Zero),
                    "autocannon must fire");
                Assert.That(entMan.GetComponent<GunComponent>(rocket).NextFire, Is.EqualTo(TimeSpan.Zero),
                    "over-limit rocket turret must not fire");
                Assert.That(entMan.GetComponent<GunComponent>(harpoon).NextFire, Is.EqualTo(TimeSpan.Zero),
                    "over-limit harpoon must not fire");
            });

            entMan.EventBus.RaiseLocalEvent(console,
                new ShuttleHarpoonMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(guns.GetAmmoCount(harpoon), Is.EqualTo(1), "over-limit harpoon must keep its ammo");
            Assert.That(entMan.GetComponent<GunComponent>(harpoon).NextFire, Is.EqualTo(TimeSpan.Zero));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatFireContinuesAfterConsoleUiCloses()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid machineGun = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, -0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 1.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        var nextBeforeClose = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                "the turret must start firing before the UI closes");
            ui.CloseUi(console, ShuttleConsoleUiKey.Key, actor);
            nextBeforeClose = entMan.GetComponent<GunComponent>(machineGun).NextFire;
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.True,
                "closing the console UI must keep the fire order");
            Assert.That(entMan.GetComponent<ShuttleTargetComponent>(attacker).Fire, Is.True,
                "the fire order must stay enabled");
            Assert.That(entMan.GetComponent<ShuttleConsoleComponent>(console).SubscribedPilots.Contains(actor), Is.False,
                "closing the UI must end piloting");
        });
        await server.WaitRunTicks(20);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.True,
                "the fire order must survive after piloting ends");
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.Not.EqualTo(nextBeforeClose),
                "the turret must keep firing after the console UI closes");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RocketTurretsHomeInOnTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid rocketTurret = default;
        EntityUid targetWall = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(80f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -2.5f, 2.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            rocketTurret = entMan.SpawnEntity("MiniShuttleRocket", new EntityCoordinates(attacker, 1.5f, 0.5f));
            targetWall = entMan.SpawnEntity("WallPlastitaniumIndestructible", new EntityCoordinates(target, 0.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, -1.5f, 2.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });

        EntityUid rocket = default;
        for (var i = 0; i < 40 && rocket == default; i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                var query = entMan.EntityQueryEnumerator<HomingProjectileComponent>();
                while (query.MoveNext(out var uid, out var homing))
                {
                    if (homing.Target != target)
                        continue;

                    rocket = uid;
                    break;
                }
            });
        }

        Assert.That(rocket, Is.Not.EqualTo(default(EntityUid)),
            "the rocket must launch with homing on the selected target");

        await server.WaitPost(() =>
        {
            // Move the target off the straight firing line; only a homing rocket can still reach it.
            xform.SetWorldPosition(target, new Vector2(80f, 25f));
        });

        var hit = false;
        for (var i = 0; i < 90 && !hit; i++)
        {
            await server.WaitRunTicks(1);
            await server.WaitAssertion(() =>
            {
                if (entMan.EntityExists(targetWall) &&
                    entMan.GetComponent<DamageableComponent>(targetWall).TotalDamage.Float() > 0f)
                    hit = true;
            });
        }

        Assert.That(hit, Is.True, "a homing rocket must hit the target grid after it moves");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatTargetsStaticGridsWithoutHelm()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid machineGun = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            // Both grids behave like anchored stations: static bodies, shuttle drive off, no helm on the target.
            entMan.EnsureComponent<ShuttleComponent>(attacker).Enabled = false;
            entMan.EnsureComponent<ShuttleComponent>(target).Enabled = false;
            shuttleSys.Disable(attacker);
            shuttleSys.Disable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, 0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 1.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True,
                "a static grid without a helm must still be lockable as a target");
            Assert.That(order!.Target, Is.EqualTo(target));
            Assert.That(order.Guns, Is.EqualTo(1), "a battery on an anchored grid must connect to its console");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(35);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.Fire, Is.True);
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                "the gun must fire at a static grid");

            var shells = 0;
            var query = entMan.EntityQueryEnumerator<ShipWeaponProjectileComponent>();
            while (query.MoveNext(out _))
                shells++;
            Assert.That(shells, Is.GreaterThan(0), "guns must launch projectiles at a static grid");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ElectricAndPlasmaTurretsUseShipResources()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var guns = server.System<GunSystem>();
        var batteries = server.System<BatterySystem>();
        var materialStorage = server.System<MaterialStorageSystem>();

        EntityUid grid = default;
        EntityUid laser = default;
        EntityUid ion = default;
        EntityUid plasma = default;
        EntityUid human = default;
        EntityUid plasmaSheet = default;
        EntityUid steelSheet = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridEnt = mapSys.CreateGridEntity(mapId);
            grid = gridEnt.Owner;
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    mapSys.SetTile(grid, gridEnt.Comp, new Vector2i(x, y), new Tile(1));
            }

            laser = entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(grid, -1.5f, 0.5f));
            ion = entMan.SpawnEntity("MiniShuttleIon", new EntityCoordinates(grid, -0.5f, 0.5f));
            plasma = entMan.SpawnEntity("MiniShuttlePlasma", new EntityCoordinates(grid, 0.5f, 0.5f));
            human = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, 1.5f, 0.5f));
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(guns.GetAmmoCount(laser), Is.EqualTo(45), "laser starts with a full battery buffer");
            Assert.That(guns.GetAmmoCount(ion), Is.EqualTo(4), "ion starts with a full battery buffer");
            Assert.That(guns.GetAmmoCount(plasma), Is.EqualTo(150), "plasma starts with a full tank");
            Assert.That(entMan.GetComponent<MaterialStorageComponent>(plasma).Storage["Plasma"], Is.EqualTo(3000));
        });

        // Without a powered APC the batteries must not recharge.
        await server.WaitPost(() =>
        {
            batteries.SetCharge((laser, entMan.GetComponent<BatteryComponent>(laser)), 1000f);
            batteries.SetCharge((ion, entMan.GetComponent<BatteryComponent>(ion)), 1000f);
        });
        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(batteries.GetCharge((laser, entMan.GetComponent<BatteryComponent>(laser))), Is.LessThanOrEqualTo(1000f),
                "unpowered laser must not recharge");
            Assert.That(batteries.GetCharge((ion, entMan.GetComponent<BatteryComponent>(ion))), Is.LessThanOrEqualTo(1000f),
                "unpowered ion cannon must not recharge");
        });

        // An APC within cable range charges both electric guns.
        await server.WaitPost(() =>
        {
            entMan.SpawnEntity("APCBasic", new EntityCoordinates(grid, 0.5f, 1.5f));
        });
        await server.WaitRunTicks(40);
        await server.WaitAssertion(() =>
        {
            Assert.That(batteries.GetCharge((laser, entMan.GetComponent<BatteryComponent>(laser))), Is.GreaterThan(1000f),
                "laser must charge from the APC");
            Assert.That(batteries.GetCharge((ion, entMan.GetComponent<BatteryComponent>(ion))), Is.GreaterThan(1000f),
                "ion cannon must charge from the APC");
        });

        // Firing spends battery charge and plasma material.
        await server.WaitAssertion(() =>
        {
            var target = new EntityCoordinates(grid, 2.5f, 1.5f);
            var laserBefore = guns.GetAmmoCount(laser);
            var ionBefore = guns.GetAmmoCount(ion);
            var plasmaBefore = guns.GetAmmoCount(plasma);
            Assert.That(laserBefore, Is.GreaterThan(0));
            Assert.That(ionBefore, Is.GreaterThan(0));
            Assert.That(plasmaBefore, Is.EqualTo(150));

            Assert.That(guns.AttemptShoot(laser, (laser, entMan.GetComponent<GunComponent>(laser)), target), Is.True);
            Assert.That(guns.AttemptShoot(ion, (ion, entMan.GetComponent<GunComponent>(ion)), target), Is.True);
            Assert.That(guns.AttemptShoot(plasma, (plasma, entMan.GetComponent<GunComponent>(plasma)), target), Is.True);

            Assert.That(guns.GetAmmoCount(laser), Is.EqualTo(laserBefore - 1), "laser shot must spend battery charge");
            Assert.That(guns.GetAmmoCount(ion), Is.EqualTo(ionBefore - 1), "ion shot must spend battery charge");
            Assert.That(guns.GetAmmoCount(plasma), Is.EqualTo(plasmaBefore - 1), "plasma shot must spend plasma");
            Assert.That(entMan.GetComponent<MaterialStorageComponent>(plasma).Storage["Plasma"], Is.EqualTo(2980));
        });

        // A plasma sheet tops the cannon up; other sheets are rejected. The tank starts full at
        // 3000 and one shot only frees 20, so drain enough before inserting a 100-plasma sheet.
        await server.WaitPost(() =>
        {
            plasmaSheet = entMan.SpawnEntity("SheetPlasma1", new EntityCoordinates(grid, 2.5f, 0.5f));
            steelSheet = entMan.SpawnEntity("SheetSteel1", new EntityCoordinates(grid, 2.5f, -0.5f));
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(materialStorage.TryInsertMaterialEntity(human, plasmaSheet, plasma), Is.False,
                "a full plasma tank must reject a sheet until there is room");
            Assert.That(materialStorage.TryChangeMaterialAmount(plasma, "Plasma", -80), Is.True,
                "the plasma tank must have room for a plasma sheet");
            Assert.That(guns.GetAmmoCount(plasma), Is.EqualTo(145));
            Assert.That(entMan.GetComponent<MaterialStorageComponent>(plasma).Storage["Plasma"], Is.EqualTo(2900));
            Assert.That(materialStorage.TryInsertMaterialEntity(human, steelSheet, plasma), Is.False,
                "only plasma should fuel the plasma cannon");
            Assert.That(materialStorage.TryInsertMaterialEntity(human, plasmaSheet, plasma), Is.True,
                "a plasma sheet must refuel the plasma cannon");
            Assert.That(guns.GetAmmoCount(plasma), Is.EqualTo(150), "one plasma sheet adds five shots");
            Assert.That(entMan.GetComponent<MaterialStorageComponent>(plasma).Storage["Plasma"], Is.EqualTo(3000));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatTargetStateReachesClientCounter()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();
        var clientUi = client.ResolveDependency<IUserInterfaceManager>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid railgun = default;
        NetEntity targetNet = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(150f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, 0.5f, 0.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, 1.5f, 0.5f));
            entMan.SpawnEntity("MiniShuttleLaser", new EntityCoordinates(attacker, -0.5f, 0.5f));
            railgun = entMan.SpawnEntity("MiniShuttleRailgun", new EntityCoordinates(attacker, 1.5f, -0.5f));
            entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(target, 0.5f, 0.5f));
            targetNet = entMan.GetNetEntity(target);

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 0.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            server.PlayerMan.SetAttachedEntity(pair.Player!, actor, true);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));
        });

        ShuttleConsoleWindow? window = null;
        for (var i = 0; i < 30 && window == null; i++)
        {
            await pair.RunTicksSync(1);
            await client.WaitAssertion(() =>
                window = clientUi.WindowRoot.Children.OfType<ShuttleConsoleWindow>().FirstOrDefault(w => w.IsOpen));
        }

        await client.WaitAssertion(() => Assert.That(window, Is.Not.Null, "shuttle console window must open for the pilot"));

        // Send a target order through the client's BUI.
        await client.WaitAssertion(() =>
        {
            var userInterface = client.EntMan.GetComponent<UserInterfaceComponent>(pair.ToClientUid(console));
            var bui = userInterface.ClientOpenInterfaces[ShuttleConsoleUiKey.Key];
            bui.SendMessage(new ShuttleTargetMessage(targetNet, false));
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True, "target lock must be created");
            Assert.That(order!.Guns, Is.EqualTo(3), "server must count all mounted turrets");
        });

        await client.WaitAssertion(() =>
        {
            var battery = window!.NavContainer.FindControl<Label>("BatteryLabel");
            Assert.That(battery, Is.Not.Null, "combat panel must have a salvo counter");
            Assert.That(battery!.Text, Is.EqualTo(Loc.GetString("shuttle-combat-battery", ("count", 3))),
                "client counter must show the server salvo size");
            var clientRailgun = client.EntMan.GetComponent<ShuttleTurretComponent>(pair.ToClientUid(railgun));
            Assert.That(clientRailgun.Range, Is.EqualTo(300f),
                "client must receive turret range for its weapon range indicator");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShuttleConsoleWindowShowsCombatMode()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true });
        await pair.Client.WaitAssertion(() =>
        {
            using var window = new ShuttleConsoleWindow();
            var nav = window.NavContainer;
            var combat = nav.FindControl<CombatModeButton>("CombatButton");
            Assert.That(combat, Is.Not.Null, "combat mode button must exist");
            Assert.That(combat!.Sight, Is.Not.Null, "red sight icon must load from the turret RSI");
            var panel = nav.FindControl<PanelContainer>("CombatPanel");
            Assert.That(panel, Is.Not.Null, "combat panel must exist");
            Assert.That(panel!.Visible, Is.False, "combat panel starts closed");
            var fireButton = nav.FindControl<Button>("FireButton");
            Assert.That(fireButton, Is.Not.Null, "auto-fire button must exist");
            Assert.That(nav.FindNameScope()?.Find("SignalButton"), Is.Null, "old device activation button must be gone");

            // Extra nav toggles and docking toggles were removed from the helm tab.
            foreach (var removed in new[] { "IFFToggle", "IFFShuttleToggle", "DockToggle", "DeviceButton1", "IffSearchCriteria" })
                Assert.That(nav.FindNameScope()?.Find(removed), Is.Null, $"{removed} must be removed from nav screen");

            var settingsControls = new Control?[]
            {
                nav.FindControl<Button>("DampenerOff"),
                nav.FindControl<Button>("DampenerOn"),
                nav.FindControl<Button>("AnchorOn"),
                combat,
            };
            foreach (var control in settingsControls)
                Assert.That(control, Is.Not.Null);

            var size = new Vector2(984, 766);
            window.SetSize = size;
            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            var rightEdge = nav.GlobalRect.Right + 0.5f;
            foreach (var control in settingsControls)
                Assert.That(control!.GlobalRect.Right, Is.LessThanOrEqualTo(rightEdge),
                    $"{control.Name} must stay inside the nav settings panel");

            var battery = nav.FindControl<Label>("BatteryLabel");
            Assert.That(battery, Is.Not.Null, "salvo counter label must exist");
            var harpoon = nav.FindControl<Button>("HarpoonButton");
            Assert.That(harpoon, Is.Not.Null, "harpoon button must exist");
            Assert.That(harpoon!.Visible, Is.False, "harpoon button is hidden when the ship has no harpoon");

            nav.UpdateTarget(new ShuttleTargetState(ShuttleTargetStatus.Tracking, new NetEntity(1), 0));
            Assert.That(battery!.Text, Is.EqualTo(Loc.GetString("shuttle-combat-battery", ("count", 0))));
            Assert.That(harpoon.Visible, Is.False, "harpoon button stays hidden without harpoons");

            nav.UpdateTarget(new ShuttleTargetState(ShuttleTargetStatus.Tracking, new NetEntity(1), 0, harpoons: 1));
            Assert.That(harpoon.Visible, Is.True, "harpoon button appears in combat panel when ship has a harpoon");
            Assert.That(fireButton!.Disabled, Is.True, "salvo button is disabled on a harpoon-only ship");

            nav.UpdateTarget(new ShuttleTargetState(ShuttleTargetStatus.Tracking, new NetEntity(1), 2, harpoons: 1, harpoonTethered: true));
            Assert.That(harpoon.Visible, Is.True);
            Assert.That(harpoon.Disabled, Is.False, "tethered harpoon can always be released");
            Assert.That(harpoon.Text, Is.EqualTo(Loc.GetString("shuttle-combat-harpoon-release")));

            nav.UpdateTarget(new ShuttleTargetState(ShuttleTargetStatus.Firing, new NetEntity(1), 4));
            Assert.That(battery.Text, Is.EqualTo(Loc.GetString("shuttle-combat-battery", ("count", 4))),
                "client counter must follow the target state");
            Assert.That(harpoon.Visible, Is.False, "harpoon button hides again once no harpoons remain");

            // Clicking a target locks it; firing starts from the fire button, while empty space fires at the click.
            var radar = nav.FindControl<ShuttleNavControl>("NavRadar");
            Assert.That(radar, Is.Not.Null, "nav radar must exist");
            ShuttleTargetMessage? clicked = null;
            window.RequestTarget += msg => clicked = msg;
            combat!.Pressed = true;
            radar!.OnTargetSelected?.Invoke(new NetEntity(2));
            Assert.That(clicked, Is.Not.Null, "clicking a target must send a target order");
            Assert.That(clicked!.Fire, Is.False, "clicking a target must only lock it");
            Assert.That(clicked.Target, Is.EqualTo(new NetEntity(2)));
            Assert.That(fireButton!.Text, Is.EqualTo(Loc.GetString("shuttle-combat-fire")),
                "fire button must wait for a separate press after locking a target");

            var point = new NetCoordinates(new NetEntity(2), new Vector2(1f, 1f));
            radar.OnCombatPointSelected?.Invoke(point);
            Assert.That(clicked, Is.Not.Null, "clicking empty space must send a point order");
            Assert.That(clicked!.Fire, Is.True, "clicking empty space in combat mode must open fire");
            Assert.That(clicked.Target, Is.Null, "a point order must not carry a target grid");
            Assert.That(clicked.Point, Is.EqualTo(point), "a point order must keep the clicked coordinates");
            Assert.That(fireButton.Text, Is.EqualTo(Loc.GetString("shuttle-combat-cease")),
                "fire button must offer cease fire for a point order");
            Assert.That(nav.FindControl<Label>("TargetLabel")!.Text, Is.EqualTo(Loc.GetString("shuttle-combat-point")));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatPointOrderFiresAtClickedPoint()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid machineGun = default;
        NetCoordinates point = default;
        var mapId = MapId.Nullspace;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            shuttleSys.Enable(attacker);

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, 0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            machineGun = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, -0.5f, -0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 0.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));

            point = entMan.GetNetCoordinates(new EntityCoordinates(attacker, new Vector2(150f, 0f)));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(null, true, point) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(30);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True,
                "clicking empty space must create a fire order");
            Assert.That(order!.Target, Is.Null, "a point order has no target grid");
            Assert.That(order.Point, Is.Not.Null, "a point order must store the clicked point");
            Assert.That(order.Point!.Value.MapId, Is.EqualTo(mapId));
            Assert.That(order.Point.Value.Position.X, Is.EqualTo(150f).Within(0.5f));
            Assert.That(order.Fire, Is.True);
            Assert.That(order.Guns, Is.EqualTo(1));
            Assert.That(entMan.GetComponent<GunComponent>(machineGun).NextFire, Is.GreaterThan(TimeSpan.Zero),
                "the turret must fire at the clicked point");

            var shells = 0;
            var query = entMan.EntityQueryEnumerator<ShipWeaponProjectileComponent>();
            while (query.MoveNext(out _))
                shells++;
            Assert.That(shells, Is.GreaterThan(0), "guns must launch projectiles at the clicked point");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(null, false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShuttleTargetComponent>(attacker), Is.False, "releasing must clear the point order");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HarpoonFiresLatchesAndPullsTargetShip()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var consoleSys = server.System<ShuttleConsoleSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var guns = server.System<GunSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid harpoon = default;
        float initialDistance = 0f;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                {
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
                }
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(60f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, -1.5f, -1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            // Harpoon-only battery: no regular turrets on purpose.
            harpoon = entMan.SpawnEntity("MiniShuttleHarpoon", new EntityCoordinates(attacker, 1.5f, -1.5f));
            // Solid collider at target center for the homing harpoon to strike.
            entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(target, 0f, 0f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, -1.5f, -0.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                consoleSys.AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));

            initialDistance = Vector2.Distance(xform.GetWorldPosition(attacker), xform.GetWorldPosition(target));
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(25);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True,
                "harpoon-only ship must keep its target lock despite having zero regular turrets");
            Assert.That(order!.Target, Is.EqualTo(target));
            Assert.That(order.Guns, Is.EqualTo(0));
            Assert.That(guns.GetAmmoCount(harpoon), Is.EqualTo(1), "auto-salvo must never spend harpoon ammo");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleHarpoonMessage(entMan.GetNetEntity(target), false) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });

        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(guns.GetAmmoCount(harpoon), Is.EqualTo(0), "harpoon button message must fire the loaded harpoon");
        });

        // Homing harpoon should fly ~60 m and hook the target ship.
        var latched = false;
        for (var i = 0; i < 12 && !latched; i++)
        {
            await server.WaitRunTicks(10);
            await server.WaitAssertion(() =>
            {
                latched = entMan.HasComponent<ShipHarpoonTetherComponent>(target);
            });
        }

        Assert.That(latched, Is.True, "harpoon projectile must latch onto the ship it hits");
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<ShipHarpoonTetherComponent>(target).SourceGrid, Is.EqualTo(attacker));
            Assert.That(guns.GetAmmoCount(harpoon), Is.EqualTo(0), "firing spends the loaded harpoon");
        });

        // Let it reel the target ship in.
        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            var now = Vector2.Distance(xform.GetWorldPosition(attacker), xform.GetWorldPosition(target));
            Assert.That(now, Is.LessThan(initialDistance - 3f),
                $"latched harpoon must pull the target ship toward the firing ship (was {initialDistance:0.0}, now {now:0.0})");

            entMan.EventBus.RaiseLocalEvent(console, new ShuttleHarpoonMessage(null, true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ShipHarpoonTetherComponent>(target), Is.False, "release button message drops the cable");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CombatMovesFireFromPunchedThroughHole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapSys = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var shuttleSys = server.System<ShuttleSystem>();
        var ui = server.System<SharedUserInterfaceSystem>();
        var tags = server.System<TagSystem>();

        EntityUid attacker = default;
        EntityUid target = default;
        EntityUid console = default;
        EntityUid actor = default;
        EntityUid turret = default;
        EntityUid blockWall = default;
        Vector2 center = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var mapId);
            var gridA = mapSys.CreateGridEntity(mapId);
            var gridB = mapSys.CreateGridEntity(mapId);
            attacker = gridA.Owner;
            target = gridB.Owner;
            for (var x = -4; x <= 4; x++)
            {
                for (var y = -4; y <= 4; y++)
                    mapSys.SetTile(attacker, gridA.Comp, new Vector2i(x, y), new Tile(1));
            }
            for (var x = -7; x <= 7; x++)
            {
                for (var y = -7; y <= 7; y++)
                    mapSys.SetTile(target, gridB.Comp, new Vector2i(x, y), new Tile(1));
            }

            entMan.EnsureComponent<ShuttleComponent>(attacker);
            entMan.EnsureComponent<ShuttleComponent>(target);
            shuttleSys.Enable(attacker);
            shuttleSys.Enable(target);
            xform.SetWorldPosition(target, new Vector2(80f, 0f));

            console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(attacker, 0.5f, 1.5f));
            var receiver = entMan.GetComponent<ApcPowerReceiverComponent>(console);
            receiver.NeedsPower = false;
            receiver.Powered = true;
            turret = entMan.SpawnEntity("MiniShuttleMachineGun", new EntityCoordinates(attacker, -0.5f, -0.5f));

            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(attacker, 0.5f, 0.5f));
            tags.AddTag(actor, CanPilotTag);
            entMan.EnsureComponent<PilotComponent>(actor);
            ui.OpenUi(console, ShuttleConsoleUiKey.Key, actor);
            if (!entMan.TryGetComponent<PilotComponent>(actor, out var pilot) || pilot.Console != console)
                server.System<ShuttleConsoleSystem>().AddPilot(console, actor, entMan.GetComponent<ShuttleConsoleComponent>(console));

            var origin = xform.GetWorldPosition(console);
            var body = entMan.GetComponent<PhysicsComponent>(target);
            center = Vector2.Transform(body.LocalCenter, xform.GetWorldMatrix(entMan.GetComponent<TransformComponent>(target)));
            var dir = (center - origin).Normalized();

            blockWall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(target, Vector2.Zero));
            xform.SetWorldPosition(blockWall, center - dir * 5f);
            xform.AnchorEntity(blockWall);

            // Intact structures well away from the punched line.
            foreach (var off in new[] { new Vector2(0f, 6f), new Vector2(0f, -6f), new Vector2(3f, 6f), new Vector2(-3f, -6f) })
            {
                var wall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(target, Vector2.Zero));
                xform.SetWorldPosition(wall, center + off);
                xform.AnchorEntity(wall);
            }

            Assert.That(entMan.GetComponent<TransformComponent>(blockWall).Anchored, Is.True);
        });
        await server.WaitRunTicks(3);

        await server.WaitAssertion(() =>
        {
            entMan.EventBus.RaiseLocalEvent(console, new ShuttleTargetMessage(entMan.GetNetEntity(target), true) { Actor = actor, UiKey = ShuttleConsoleUiKey.Key });
        });
        await server.WaitRunTicks(40);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.AimLocal, Is.Null, "center line hits an intact wall, so guns keep aiming there");
            Assert.That(entMan.GetComponent<GunComponent>(turret).NextFire, Is.GreaterThan(TimeSpan.Zero), "turret is firing");
        });

        // Simulate punching the corridor straight through the target: delete the blocking wall.
        await server.WaitPost(() => entMan.DeleteEntity(blockWall));
        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.TryGetComponent<ShuttleTargetComponent>(attacker, out var order), Is.True);
            Assert.That(order!.AimLocal, Is.Not.Null, "after punching a tunnel the battery must pick another point");
            var aimWorld = Vector2.Transform(order.AimLocal!.Value,
                xform.GetWorldMatrix(entMan.GetComponent<TransformComponent>(target)));
            Assert.That(Vector2.Distance(aimWorld, center), Is.GreaterThan(2f), "aim point moved away from the tunnel");
        });

        await pair.CleanReturnAsync();
    }
}
