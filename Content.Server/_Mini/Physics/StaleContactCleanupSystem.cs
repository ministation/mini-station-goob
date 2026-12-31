// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;
using Robust.Shared.Physics.Dynamics.Contacts;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Physics;

/// <summary>
/// Drops contacts between inactive bodies that no longer overlap.
/// The engine skips sleeping and static pairs in CollideContacts before checking broadphase overlap,
/// so contacts left behind by moving grids or sleeping bodies moved by content stay in the active
/// contact list forever and every physics step has to walk them. This sweeps them up so the list
/// does not grow over a long round.
/// </summary>
public sealed class StaleContactCleanupSystem : EntitySystem
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private readonly List<(Contact Contact, EntityUid EntityA, EntityUid EntityB)> _stale = new();
    private TimeSpan _nextRun;

    public override void Update(float frameTime)
    {
        if (_timing.CurTime < _nextRun)
            return;

        _nextRun = _timing.CurTime + Interval;
        CleanupStaleContacts();
    }

    /// <summary>
    /// Destroys contacts between inactive bodies that no longer overlap in the broadphase.
    /// Public so tests can run it directly.
    /// </summary>
    public void CleanupStaleContacts()
    {
        _stale.Clear();

        var query = EntityQueryEnumerator<PhysicsComponent, FixturesComponent>();
        while (query.MoveNext(out var uid, out var body, out var fixtures))
        {
            if (body.ContactCount == 0 || fixtures.FixtureCount == 0)
                continue;

            var contacts = _physics.GetContacts((uid, fixtures));
            while (contacts.MoveNext(out var contact))
            {
                // Every contact is enumerated from both bodies; handle it once.
                if (contact.EntityA != uid)
                    continue;

                if (!IsInactive(contact) || HasOverlap(contact))
                    continue;

                _stale.Add((contact, contact.EntityA, contact.EntityB));
            }
        }

        foreach (var (contact, entityA, entityB) in _stale)
        {
            // EndCollideEvent may destroy contacts and return them to the pool, so re-check identity.
            if (contact.Deleting || contact.FixtureA == null || contact.FixtureB == null)
                continue;

            if (contact.EntityA != entityA || contact.EntityB != entityB)
                continue;

            _physics.DestroyContact(contact);
        }

        _stale.Clear();
    }

    private static bool IsInactive(Contact contact)
    {
        var bodyA = contact.BodyA;
        var bodyB = contact.BodyB;
        if (bodyA == null || bodyB == null)
            return false;

        var activeA = bodyA.Awake && bodyA.BodyType != BodyType.Static;
        var activeB = bodyB.Awake && bodyB.BodyType != BodyType.Static;
        return !activeA && !activeB;
    }

    private bool HasOverlap(Contact contact)
    {
        var fixtureA = contact.FixtureA;
        var fixtureB = contact.FixtureB;
        if (fixtureA == null || fixtureB == null)
            return false;

        var indexA = contact.ChildIndexA;
        var indexB = contact.ChildIndexB;
        if (indexA >= fixtureA.Proxies.Length || indexB >= fixtureB.Proxies.Length)
            return false;

        var xformA = contact.XformA;
        var xformB = contact.XformB;
        if (xformA == null || xformB == null || xformA.MapUid == null || xformA.MapUid != xformB.MapUid)
            return false;

        // Grid-grid contacts are managed by the engine's grid collision code; leave them alone.
        if (HasComp<MapGridComponent>(contact.EntityA) || HasComp<MapGridComponent>(contact.EntityB))
            return true;

        if (!_lookup.TryGetCurrentBroadphase(xformA, out var broadphaseA) ||
            !_lookup.TryGetCurrentBroadphase(xformB, out var broadphaseB))
        {
            return false;
        }

        var proxyA = fixtureA.Proxies[indexA];
        var proxyB = fixtureB.Proxies[indexB];

        if (broadphaseA.Owner == broadphaseB.Owner)
            return proxyA.AABB.Intersects(proxyB.AABB);

        var worldA = _transform.GetWorldMatrix(broadphaseA.Owner).TransformBox(proxyA.AABB);
        var worldB = _transform.GetWorldMatrix(broadphaseB.Owner).TransformBox(proxyB.AABB);
        return worldA.Intersects(worldB);
    }
}
