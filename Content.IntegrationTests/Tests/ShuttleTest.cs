// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests
{
    [TestFixture]
    public sealed class ShuttleTest
    {
        [Test]
        public async Task Test()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;
            await server.WaitIdleAsync();

            var entManager = server.ResolveDependency<IEntityManager>();
            var physicsSystem = entManager.System<SharedPhysicsSystem>();

            PhysicsComponent gridPhys = null;

            var map = await pair.CreateTestMap();

            await server.WaitAssertion(() =>
            {
                var mapId = map.MapId;
                var grid = map.Grid;

                Assert.Multiple(() =>
                {
                    Assert.That(entManager.HasComponent<ShuttleComponent>(grid));
                    Assert.That(entManager.TryGetComponent(grid, out gridPhys));
                });
                Assert.Multiple(() =>
                {
                    Assert.That(gridPhys.BodyType, Is.EqualTo(BodyType.Dynamic));
                    Assert.That(entManager.GetComponent<TransformComponent>(grid).LocalPosition, Is.EqualTo(Vector2.Zero));
                });
                physicsSystem.ApplyLinearImpulse(grid, Vector2.One, body: gridPhys);
            });

            await server.WaitRunTicks(1);

            await server.WaitAssertion(() =>
            {
                Assert.That(entManager.GetComponent<TransformComponent>(map.Grid).LocalPosition, Is.Not.EqualTo(Vector2.Zero));
            });
            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task CruiseDampeningHoldsSpeed()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;
            await server.WaitIdleAsync();

            var entMan = server.ResolveDependency<IEntityManager>();
            var shuttleSystem = server.System<ShuttleSystem>();
            var map = await pair.CreateTestMap();

            await server.WaitAssertion(() =>
            {
                var grid = map.Grid.Owner;
                var shuttle = entMan.GetComponent<ShuttleComponent>(grid);
                var console = entMan.SpawnEntity("ComputerShuttle", new EntityCoordinates(grid, 0.5f, 0.5f));

                Assert.Multiple(() =>
                {
                    Assert.That(shuttle.DampingModifiers[InertiaDampeningMode.Cruise], Is.EqualTo(0f),
                        "Cruise must apply zero damping so a cruising shuttle keeps its speed.");
                    Assert.That(shuttle.DampingModifier, Is.EqualTo(0.5f),
                        "A shuttle must start in Dampen mode.");
                });

                entMan.EventBus.RaiseLocalEvent(console, new SetInertiaDampeningRequest { Mode = InertiaDampeningMode.Cruise });
                Assert.Multiple(() =>
                {
                    Assert.That(shuttle.BodyModifier, Is.EqualTo(0f), "Cruise must select zero body damping.");
                    Assert.That(shuttle.DampingModifier, Is.EqualTo(0f), "Cruise must disable applied damping.");
                    Assert.That(shuttleSystem.NfGetInertiaDampeningMode(console), Is.EqualTo(InertiaDampeningMode.Cruise));
                });

                entMan.EventBus.RaiseLocalEvent(console, new SetInertiaDampeningRequest { Mode = InertiaDampeningMode.Dampen });
                Assert.Multiple(() =>
                {
                    Assert.That(shuttle.BodyModifier, Is.EqualTo(0.5f), "Dampen must restore 0.5 body damping.");
                    Assert.That(shuttle.DampingModifier, Is.EqualTo(0.5f), "Leaving Cruise must re-apply damping.");
                    Assert.That(shuttleSystem.NfGetInertiaDampeningMode(console), Is.EqualTo(InertiaDampeningMode.Dampen));
                });

                // Maps made before the fix still carry the legacy Cruise value; it must still hold speed.
                shuttle.DampingModifiers[InertiaDampeningMode.Cruise] = 0.0075f;
                entMan.EventBus.RaiseLocalEvent(console, new SetInertiaDampeningRequest { Mode = InertiaDampeningMode.Cruise });
                Assert.Multiple(() =>
                {
                    Assert.That(shuttle.BodyModifier, Is.EqualTo(0f), "Legacy Cruise maps must still select zero damping.");
                    Assert.That(shuttle.DampingModifier, Is.EqualTo(0f), "Legacy Cruise maps must still disable applied damping.");
                    Assert.That(shuttleSystem.NfGetInertiaDampeningMode(console), Is.EqualTo(InertiaDampeningMode.Cruise));
                });

                // Damping stays off while in FTL, but the selected mode is remembered for arrival.
                var ftl = entMan.EnsureComponent<FTLComponent>(grid);
                ftl.State = FTLState.Travelling;
                shuttle.DampingModifier = 0f;
                entMan.EventBus.RaiseLocalEvent(console, new SetInertiaDampeningRequest { Mode = InertiaDampeningMode.Anchor });
                Assert.Multiple(() =>
                {
                    Assert.That(shuttle.BodyModifier, Is.EqualTo(2f), "Anchor must be remembered during FTL.");
                    Assert.That(shuttle.DampingModifier, Is.EqualTo(0f), "FTL must keep applied damping at zero.");
                });

                var completed = new FTLCompletedEvent(grid, map.MapUid);
                entMan.EventBus.RaiseLocalEvent(grid, ref completed);
                Assert.That(shuttle.DampingModifier, Is.EqualTo(2f),
                    "Finishing FTL must restore the selected damping mode.");
            });

            await pair.CleanReturnAsync();
        }
    }
}