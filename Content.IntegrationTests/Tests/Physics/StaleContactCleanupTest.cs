// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Mini.Physics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests.Physics;

/// <summary>
/// Sleeping and static bodies can move while remaining inactive (grids move through transforms,
/// content moves sleeping entities). Stale contacts of separated bodies must be swept up even
/// though the engine skips inactive pairs before checking overlap.
/// </summary>
[TestFixture]
[TestOf(typeof(StaleContactCleanupSystem))]
public sealed class StaleContactCleanupTest
{
    [Test]
    public async Task InactiveContactIsDroppedWhenBodyMovesAway()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var physics = server.System<SharedPhysicsSystem>();
        var fixtures = server.System<FixtureSystem>();
        var transform = server.System<SharedTransformSystem>();
        var cleanup = server.System<StaleContactCleanupSystem>();

        var map = await pair.CreateTestMap();
        EntityUid a = default;
        EntityUid b = default;
        EntityUid c = default;
        EntityUid d = default;

        await server.WaitPost(() =>
        {
            a = SpawnBody(entMan, fixtures, physics, map.Grid.Owner, new Vector2(0.5f, 0.5f), BodyType.Dynamic, 1, 2);
            b = SpawnBody(entMan, fixtures, physics, map.Grid.Owner, new Vector2(0.5f, 0.5f), BodyType.Static, 2, 1);

            // Control pair that stays on top of each other and must keep its contact.
            c = SpawnBody(entMan, fixtures, physics, map.Grid.Owner, new Vector2(0.5f, 3.5f), BodyType.Static, 2, 1);
            d = SpawnBody(entMan, fixtures, physics, map.Grid.Owner, new Vector2(0.5f, 3.5f), BodyType.Dynamic, 1, 2);

            physics.WakeBody(a, body: entMan.GetComponent<PhysicsComponent>(a));
            physics.WakeBody(d, body: entMan.GetComponent<PhysicsComponent>(d));
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PhysicsComponent>(a).ContactCount, Is.EqualTo(1), "the overlapping bodies should have a contact");
            Assert.That(entMan.GetComponent<PhysicsComponent>(c).ContactCount, Is.EqualTo(1));
        });

        await server.WaitPost(() =>
        {
            physics.SetAwake((a, entMan.GetComponent<PhysicsComponent>(a)), false);
            physics.SetAwake((d, entMan.GetComponent<PhysicsComponent>(d)), false);

            // Move B away without waking anything; the control pair stays in place.
            transform.SetLocalPosition(b, new Vector2(10f, 0.5f));
        });

        await server.WaitRunTicks(2);

        // Both bodies are inactive, so the engine leaves the stale contact in place.
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PhysicsComponent>(a).Awake, Is.False);
            Assert.That(entMan.GetComponent<PhysicsComponent>(d).Awake, Is.False);
            Assert.That(entMan.GetComponent<PhysicsComponent>(a).ContactCount, Is.EqualTo(1));
        });

        await server.WaitPost(() => cleanup.CleanupStaleContacts());

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<PhysicsComponent>(a).ContactCount, Is.EqualTo(0), "contact between separated bodies should be dropped");
            Assert.That(entMan.GetComponent<PhysicsComponent>(b).ContactCount, Is.EqualTo(0));
            Assert.That(entMan.GetComponent<PhysicsComponent>(c).ContactCount, Is.EqualTo(1), "overlapping bodies should keep their contact");
            Assert.That(entMan.GetComponent<PhysicsComponent>(d).ContactCount, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnBody(
        IEntityManager entMan,
        FixtureSystem fixtures,
        SharedPhysicsSystem physics,
        EntityUid grid,
        Vector2 position,
        BodyType bodyType,
        int layer,
        int mask)
    {
        var uid = entMan.SpawnAttachedTo(null, new EntityCoordinates(grid, position));
        var body = entMan.AddComponent<PhysicsComponent>(uid);
        physics.SetBodyType(uid, bodyType, body: body);
        fixtures.TryCreateFixture(uid, new PhysShapeCircle(0.5f), "fix1", collisionLayer: layer, collisionMask: mask);
        physics.SetCanCollide(uid, true);
        return uid;
    }
}
