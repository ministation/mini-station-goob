// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server._Mini.TypanWar;
using Content.Server.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests
{
    [TestFixture]
    public sealed class ShuttleTest
    {
        [TestCase(9.99f, "SectorDeflectorNT", 0)]
        [TestCase(10f, "SectorDeflectorNT", 1)]
        [TestCase(25f, "SectorDeflectorTypan", 1)]
        public async Task SectorDeflector(float speed, string effect, int flashes)
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;
            var map = await pair.CreateTestMap();
            var entities = server.EntMan;
            var physics = server.System<SharedPhysicsSystem>();
            EntityUid shuttle = default;

            await server.WaitAssertion(() =>
            {
                entities.AddComponent<SectorDeflectorComponent>(map.Grid).Effect = effect;
                var maps = server.System<SharedMapSystem>();
                var grid = maps.CreateGridEntity(map.MapId);
                shuttle = grid.Owner;
                // Start in contact so drag cannot lower the speed before the first collision.
                server.System<SharedTransformSystem>().SetWorldPosition(shuttle, new Vector2(-0.999f, 0));
                maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);
                physics.SetLinearVelocity(shuttle, Vector2.UnitX * speed);
            });

            await server.WaitRunTicks(3);
            await server.WaitAssertion(() =>
            {
                Assert.That(entities.EntityQuery<MetaDataComponent>().Count(m => m.EntityPrototype?.ID == effect),
                    Is.EqualTo(flashes));
                if (flashes > 0)
                {
                    Assert.That(entities.GetComponent<PhysicsComponent>(shuttle).LinearVelocity, Is.EqualTo(Vector2.Zero));
                    Assert.That(entities.GetComponent<PhysicsComponent>(map.Grid).LinearVelocity, Is.EqualTo(Vector2.Zero));
                }
            });
            await pair.CleanReturnAsync();
        }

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
    }
}
