// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Doors.Systems;
using Content.Shared.Doors.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Doors
{
    [TestFixture]
    [TestOf(typeof(AirlockComponent))]
    public sealed class AirlockTest
    {
        [TestPrototypes]
        private const string Prototypes = @"
- type: entity
  name: AirlockPhysicsDummy
  id: AirlockPhysicsDummy
  components:
  - type: Physics
    bodyType: Dynamic
  - type: GravityAffected
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
            bounds: ""-0.49,-0.49,0.49,0.49""
        layer:
        - Impassable

- type: entity
  name: AirlockDummy
  id: AirlockDummy
  components:
  - type: Door
  - type: Airlock
  - type: DoorBolt
  - type: ApcPowerReceiver
    needsPower: false
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
            bounds: ""-0.49,-0.49,0.49,0.49""
        mask:
        - Impassable

- type: entity
  name: AirlockTimingDummy
  id: AirlockTimingDummy
  components:
  - type: Door
    openTimeOne: 0.1
    openTimeTwo: 0.3
    closeTimeOne: 0.2
    closeTimeTwo: 0.5
  - type: Airlock
  - type: Occluder
  - type: DoorBolt
  - type: ApcPowerReceiver
    needsPower: false
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
            bounds: ""-0.49,-0.49,0.49,0.49""
        density: 100
        mask:
        - FullTileMask
        layer:
        - AirlockLayer

- type: entity
  name: AirlockBlockerDummy
  id: AirlockBlockerDummy
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
            bounds: ""-0.49,-0.49,0.49,0.49""
        mask:
        - FullTileMask
        layer:
        - MobLayer
";
        [Test]
        public async Task OpenCloseDestroyTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var doors = entityManager.EntitySysManager.GetEntitySystem<DoorSystem>();

            EntityUid airlock = default;
            DoorComponent doorComponent = null;

            await server.WaitAssertion(() =>
            {
                airlock = entityManager.SpawnEntity("AirlockDummy", MapCoordinates.Nullspace);

#pragma warning disable NUnit2045 // Interdependent assertions.
                Assert.That(entityManager.TryGetComponent(airlock, out doorComponent), Is.True);
                Assert.That(doorComponent.State, Is.EqualTo(DoorState.Closed));
#pragma warning restore NUnit2045
            });

            await server.WaitIdleAsync();

            await server.WaitAssertion(() =>
            {
                doors.StartOpening(airlock);
                Assert.That(doorComponent.State, Is.EqualTo(DoorState.Opening));
            });

            await server.WaitIdleAsync();

            await PoolManager.WaitUntil(server, () => doorComponent.State == DoorState.Open);

            Assert.That(doorComponent.State, Is.EqualTo(DoorState.Open));

            await server.WaitAssertion(() =>
            {
                doors.TryClose(airlock);
                Assert.That(doorComponent.State, Is.EqualTo(DoorState.Closing));
            });

            await PoolManager.WaitUntil(server, () => doorComponent.State == DoorState.Closed);

            Assert.That(doorComponent.State, Is.EqualTo(DoorState.Closed));

            await server.WaitAssertion(() =>
            {
                Assert.DoesNotThrow(() =>
                {
                    entityManager.DeleteEntity(airlock);
                });
            });

            server.RunTicks(5);

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task OpenClosePhasesTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var doors = entityManager.EntitySysManager.GetEntitySystem<DoorSystem>();
            var timing = server.ResolveDependency<IGameTiming>();
            var tolerance = 3 * timing.TickPeriod.TotalSeconds;
            var map = await pair.CreateTestMap();

            EntityUid airlock = default;
            DoorComponent door = null;
            PhysicsComponent physics = null;
            OccluderComponent occluder = null;

            await server.WaitAssertion(() =>
            {
                airlock = entityManager.SpawnEntity("AirlockTimingDummy", map.GridCoords);
                door = entityManager.GetComponent<DoorComponent>(airlock);
                physics = entityManager.GetComponent<PhysicsComponent>(airlock);
                occluder = entityManager.GetComponent<OccluderComponent>(airlock);
            });
            await server.WaitIdleAsync();

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                });
            });

            // Opening phase 1: still solid, then partially open and passable with a distinct second phase.
            TimeSpan openStart = default;
            await server.WaitAssertion(() =>
            {
                openStart = timing.CurTime;
                doors.StartOpening(airlock);
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Opening));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                });
            });
            await server.WaitIdleAsync();

            await PoolManager.WaitUntil(server, () => door.Partial, maxTicks: 120);
            await server.WaitAssertion(() =>
            {
                var next = door.NextStateChange;
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Opening));
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                    Assert.That((timing.CurTime - openStart).TotalSeconds,
                        Is.EqualTo(door.OpenTimeOne.TotalSeconds).Within(tolerance));
                    Assert.That(next, Is.Not.Null);
                });
                Assert.That((next!.Value - timing.CurTime).TotalSeconds,
                    Is.EqualTo(door.OpenTimeTwo.TotalSeconds).Within(tolerance));
            });

            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 180);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Open));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                    Assert.That((timing.CurTime - openStart).TotalSeconds,
                        Is.EqualTo((door.OpenTimeOne + door.OpenTimeTwo).TotalSeconds).Within(tolerance));
                });
            });

            // Closing phase 1: still passable, then solid again for the second phase.
            TimeSpan closeStart = default;
            await server.WaitAssertion(() =>
            {
                closeStart = timing.CurTime;
                Assert.That(doors.TryClose(airlock), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closing));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                });
            });
            await server.WaitIdleAsync();

            await PoolManager.WaitUntil(server, () => door.Partial, maxTicks: 120);
            await server.WaitAssertion(() =>
            {
                var next = door.NextStateChange;
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closing));
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                    Assert.That((timing.CurTime - closeStart).TotalSeconds,
                        Is.EqualTo(door.CloseTimeOne.TotalSeconds).Within(tolerance));
                    Assert.That(next, Is.Not.Null);
                });
                Assert.That((next!.Value - timing.CurTime).TotalSeconds,
                    Is.EqualTo(door.CloseTimeTwo.TotalSeconds).Within(tolerance));
            });

            await PoolManager.WaitUntil(server, () => door.State == DoorState.Closed, maxTicks: 180);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                    Assert.That((timing.CurTime - closeStart).TotalSeconds,
                        Is.EqualTo((door.CloseTimeOne + door.CloseTimeTwo).TotalSeconds).Within(tolerance));
                });
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task ClosingReversesForObstacleTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var doors = entityManager.EntitySysManager.GetEntitySystem<DoorSystem>();
            var map = await pair.CreateTestMap();

            EntityUid airlock = default;
            EntityUid blocker = default;
            DoorComponent door = null;
            PhysicsComponent physics = null;
            OccluderComponent occluder = null;

            await server.WaitAssertion(() =>
            {
                airlock = entityManager.SpawnEntity("AirlockTimingDummy", map.GridCoords);
                door = entityManager.GetComponent<DoorComponent>(airlock);
                physics = entityManager.GetComponent<PhysicsComponent>(airlock);
                occluder = entityManager.GetComponent<OccluderComponent>(airlock);
            });
            await server.WaitIdleAsync();

            await server.WaitAssertion(() => doors.StartOpening(airlock));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 180);

            // Start closing while the doorway is clear, then put a blocker into it before the partial close phase.
            await server.WaitAssertion(() =>
            {
                Assert.That(doors.TryClose(airlock), Is.True);
                Assert.That(door.State, Is.EqualTo(DoorState.Closing));
            });
            await server.WaitIdleAsync();
            await server.WaitRunTicks(3);
            await server.WaitPost(() => blocker = entityManager.SpawnEntity("AirlockBlockerDummy", map.GridCoords));
            await server.WaitIdleAsync();

            // The blocked partial close must reverse to Open instead of closing on the blocker.
            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 120);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Open));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                    Assert.That(door.CurrentlyCrushing, Is.Empty);
                    Assert.That(door.NextStateChange, Is.Not.Null);
                });
            });

            // While the blocker stays, the door keeps retrying but stays Open and passable (not stuck in Closing).
            await server.WaitRunTicks(90);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Open));
                    Assert.That(physics.CanCollide, Is.False);
                });
            });

            // Removing the blocker lets the retry finish closing the door.
            await server.WaitPost(() => entityManager.DeleteEntity(blocker));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.State == DoorState.Closed, maxTicks: 240);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                });
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task PartialCloseReversesToOpeningTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var doors = entityManager.EntitySysManager.GetEntitySystem<DoorSystem>();
            var map = await pair.CreateTestMap();

            EntityUid airlock = default;
            DoorComponent door = null;
            PhysicsComponent physics = null;
            OccluderComponent occluder = null;

            await server.WaitAssertion(() =>
            {
                airlock = entityManager.SpawnEntity("AirlockTimingDummy", map.GridCoords);
                door = entityManager.GetComponent<DoorComponent>(airlock);
                physics = entityManager.GetComponent<PhysicsComponent>(airlock);
                occluder = entityManager.GetComponent<OccluderComponent>(airlock);
            });
            await server.WaitIdleAsync();

            await server.WaitAssertion(() => doors.StartOpening(airlock));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 180);

            await server.WaitAssertion(() => Assert.That(doors.TryClose(airlock), Is.True));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.Partial, maxTicks: 120);

            // Reopen while the door is already solid and partially closed.
            await server.WaitAssertion(() =>
            {
                Assert.That(doors.TryOpen(airlock), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Opening));
                    Assert.That(door.Partial, Is.False);
                });
            });
            await server.WaitIdleAsync();

            // The reopening must run through the partial open phase so the door becomes passable again.
            await PoolManager.WaitUntil(server, () => door.Partial, maxTicks: 120);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Opening));
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                });
            });

            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 180);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Open));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.False);
                    Assert.That(occluder.Enabled, Is.False);
                });
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task ClosingFinishesWhenBoltedTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var entityManager = server.ResolveDependency<IEntityManager>();
            var doors = entityManager.EntitySysManager.GetEntitySystem<DoorSystem>();

            EntityUid airlock = default;
            DoorComponent door = null;
            DoorBoltComponent bolts = null;
            var map = await pair.CreateTestMap();
            PhysicsComponent physics = null;
            OccluderComponent occluder = null;

            await server.WaitAssertion(() =>
            {
                airlock = entityManager.SpawnEntity("AirlockTimingDummy", map.GridCoords);
                door = entityManager.GetComponent<DoorComponent>(airlock);
                bolts = entityManager.GetComponent<DoorBoltComponent>(airlock);
                physics = entityManager.GetComponent<PhysicsComponent>(airlock);
                occluder = entityManager.GetComponent<OccluderComponent>(airlock);
            });
            await server.WaitIdleAsync();

            await server.WaitAssertion(() => doors.StartOpening(airlock));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.State == DoorState.Open, maxTicks: 180);

            await server.WaitAssertion(() => Assert.That(doors.TryClose(airlock), Is.True));
            await server.WaitIdleAsync();
            await PoolManager.WaitUntil(server, () => door.Partial, maxTicks: 120);

            // Bolting the door mid-close must not cancel the already running close or reopen the door.
            await server.WaitAssertion(() => Assert.That(doors.TrySetBoltDown((airlock, bolts), true, requirePower: false), Is.True));
            await server.WaitIdleAsync();

            await PoolManager.WaitUntil(server, () => door.State == DoorState.Closed, maxTicks: 180);
            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    Assert.That(door.State, Is.EqualTo(DoorState.Closed));
                    Assert.That(door.Partial, Is.False);
                    Assert.That(physics.CanCollide, Is.True);
                    Assert.That(occluder.Enabled, Is.True);
                });
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task AirlockBlockTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            await server.WaitIdleAsync();

            var entityManager = server.ResolveDependency<IEntityManager>();
            var physicsSystem = entityManager.System<SharedPhysicsSystem>();
            var xformSystem = entityManager.System<SharedTransformSystem>();

            PhysicsComponent physBody = null;
            EntityUid airlockPhysicsDummy = default;
            EntityUid airlock = default;
            DoorComponent doorComponent = null;

            var airlockPhysicsDummyStartingX = -1;

            var map = await pair.CreateTestMap();

            await server.WaitAssertion(() =>
            {
                var humanCoordinates = new MapCoordinates(new Vector2(airlockPhysicsDummyStartingX, 0), map.MapId);
                airlockPhysicsDummy = entityManager.SpawnEntity("AirlockPhysicsDummy", humanCoordinates);

                airlock = entityManager.SpawnEntity("AirlockDummy", new MapCoordinates(new Vector2(0, 0), map.MapId));

                Assert.Multiple(() =>
                {
                    Assert.That(entityManager.TryGetComponent(airlockPhysicsDummy, out physBody), Is.True);
                    Assert.That(entityManager.TryGetComponent(airlock, out doorComponent), Is.True);
                });
                Assert.That(doorComponent.State, Is.EqualTo(DoorState.Closed));
            });

            await server.WaitIdleAsync();

            // Push the human towards the airlock
            await server.WaitAssertion(() => Assert.That(physBody, Is.Not.EqualTo(null)));
            await server.WaitPost(() =>
            {
                physicsSystem.SetLinearVelocity(airlockPhysicsDummy, new Vector2(0.5f, 0f), body: physBody);
            });

            for (var i = 0; i < 240; i += 10)
            {
                // Keep the airlock awake so they collide
                await server.WaitPost(() =>
                {
                    physicsSystem.WakeBody(airlock);
                });

                await server.WaitRunTicks(10);
                await server.WaitIdleAsync();
            }

            // Sanity check
            // Sloth: Okay I'm sorry but I hate having to rewrite tests for every refactor
            // If you see this yell at me in discord so I can continue to pretend this didn't happen.
            // REMINDER THAT I STILL HAVE TO FIX THIS TEST EVERY OTHER PHYSICS PR
            // _transform.GetMapCoordinates(UID HERE, xform: Assert.That(AirlockPhysicsDummy.Transform).X, Is.GreaterThan(AirlockPhysicsDummyStartingX));

            // Blocked by the airlock
            await server.WaitAssertion(() =>
            {
                Assert.That(Math.Abs(xformSystem.GetWorldPosition(airlockPhysicsDummy).X - 1), Is.GreaterThan(0.01f));
            });
            await pair.CleanReturnAsync();
        }
    }
}