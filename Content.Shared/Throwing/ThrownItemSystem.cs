// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._Trauma.Throwing; // Trauma
using Content.Shared._Goobstation.Wizard.TimeStop;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Gravity;
using Content.Shared.Physics;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Projectiles;
using Robust.Shared.Map.Events;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared.Throwing
{
    /// <summary>
    ///     Handles throwing landing and collisions.
    /// </summary>
    public sealed partial class ThrownItemSystem : EntitySystem // Goob
    {
        [Dependency] private readonly IGameTiming _gameTiming = default!;
        [Dependency] private readonly INetManager _netMan = default!;
        [Dependency] private readonly ISharedAdminLogManager _adminLogger = default!;
        [Dependency] private readonly FixtureSystem _fixtures = default!;
        [Dependency] private readonly SharedBroadphaseSystem _broadphase = default!;
        [Dependency] private readonly SharedPhysicsSystem _physics = default!;
        [Dependency] private readonly SharedGravitySystem _gravity = default!;

        private const string ThrowingFixture = "throw-fixture";

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<ThrownItemComponent, MapInitEvent>(OnMapInit);
            SubscribeLocalEvent<ThrownItemComponent, PhysicsSleepEvent>(OnSleep);
            SubscribeLocalEvent<ThrownItemComponent, StartCollideEvent>(HandleCollision);
            SubscribeLocalEvent<ThrownItemComponent, PreventCollideEvent>(PreventCollision);
            SubscribeLocalEvent<ThrownItemComponent, ThrowEvent>(ThrowItem);
            SubscribeLocalEvent<EntityTerminatingEvent>(OnThrowerTerminating); // Goob - don't network a thrower that is being deleted
            SubscribeLocalEvent<BeforeSerializationEvent>(OnBeforeSerialization); // Goob - don't serialize a thrower the save skips

            SubscribeLocalEvent<PullStartedMessage>(HandlePullStarted);
        }

        private void OnMapInit(EntityUid uid, ThrownItemComponent component, MapInitEvent args)
        {
            component.ThrownTime ??= _gameTiming.CurTime;
        }

        private void ThrowItem(EntityUid uid, ThrownItemComponent component, ref ThrowEvent @event)
        {
            if (!TryComp(uid, out FixturesComponent? fixturesComponent) ||
                fixturesComponent.Fixtures.Count != 1 ||
                !TryComp<PhysicsComponent>(uid, out var body))
            {
                return;
            }

            var fixture = fixturesComponent.Fixtures.Values.First();
            var shape = fixture.Shape;
            _fixtures.TryCreateFixture(uid, shape, ThrowingFixture, hard: false, collisionMask: (int) CollisionGroup.ThrownItem, manager: fixturesComponent, body: body);
        }

        private void HandleCollision(EntityUid uid, ThrownItemComponent component, ref StartCollideEvent args)
        {
            if (!args.OtherFixture.Hard)
                return;

            if (args.OtherEntity == component.Thrower)
                return;

            if (TryDeferCollision(args.OurEntity, args.OtherEntity)) // Goob
                return;

            ThrowCollideInteraction(component, args.OurEntity, args.OtherEntity);
        }

        private void PreventCollision(EntityUid uid, ThrownItemComponent component, ref PreventCollideEvent args)
        {
            if (args.OtherEntity == component.Thrower)
            {
                args.Cancelled = true;
            }
        }

        private void OnSleep(EntityUid uid, ThrownItemComponent thrownItem, ref PhysicsSleepEvent @event)
        {
            DeferSleepStop(uid, thrownItem); // Goob - stopping a throw inside the sleep event corrupts the awake state
        }

        private void HandlePullStarted(PullStartedMessage message)
        {
            // TODO: this isn't directed so things have to be done the bad way
            if (TryComp(message.PulledUid, out ThrownItemComponent? thrownItemComponent))
                StopThrow(message.PulledUid, thrownItemComponent);
        }

        // Goob - a thrown item must not keep a reference to a thrower that is being deleted, the
        // networked state would fail to resolve it on every PVS tick until the throw ends.
        private void OnThrowerTerminating(ref EntityTerminatingEvent args)
        {
            if (!_netMan.IsServer)
                return;

            var terminated = args.Entity.Owner;
            var query = EntityQueryEnumerator<ThrownItemComponent>();
            while (query.MoveNext(out var uid, out var thrown))
            {
                if (thrown.Thrower != terminated)
                    continue;

                thrown.Thrower = null;
                Dirty(uid, thrown);
            }

            // Goob - Thrower в ThrownItemComponent и PredictedThrownItemComponent может разойтись:
            // гарпун/трос перезаписывают Thrower первого, не трогая второй. Чистим их независимо.
            var predictedQuery = EntityQueryEnumerator<PredictedThrownItemComponent>();
            while (predictedQuery.MoveNext(out var uid, out var predicted))
            {
                if (predicted.Thrower != terminated)
                    continue;

                predicted.Thrower = null;
                Dirty(uid, predicted);
            }
        }

        // Goob - a thrown item must not keep a reference to a thrower that the save skips, otherwise
        // entity_serializer logs "Encountered a reference to a missing entity" and writes "invalid".
        // Non-savable entities (player mobs and ghosts use "save: false") are skipped by map saving.
        private void OnBeforeSerialization(BeforeSerializationEvent ev)
        {
            var query = EntityQueryEnumerator<ThrownItemComponent>();
            while (query.MoveNext(out var uid, out var thrown))
            {
                if (thrown.Thrower is not { } thrower ||
                    !IsSaved(uid, ev.Entities) ||
                    IsSaved(thrower, ev.Entities))
                    continue;

                thrown.Thrower = null;
                Dirty(uid, thrown);
            }

            var predictedQuery = EntityQueryEnumerator<PredictedThrownItemComponent>();
            while (predictedQuery.MoveNext(out var uid, out var predicted))
            {
                if (predicted.Thrower is not { } thrower ||
                    !IsSaved(uid, ev.Entities) ||
                    IsSaved(thrower, ev.Entities))
                    continue;

                predicted.Thrower = null;
                Dirty(uid, predicted);
            }
        }

        /// <summary>
        /// Whether the entity will be written by the current save: it is savable and is one of the save
        /// roots or one of their transform children.
        /// </summary>
        private bool IsSaved(EntityUid uid, HashSet<EntityUid> roots)
        {
            while (uid.IsValid())
            {
                if (!TryComp(uid, out MetaDataComponent? meta) || meta.EntityPrototype?.MapSavable == false)
                    return false;

                if (roots.Contains(uid))
                    return true;

                if (!TryComp(uid, out TransformComponent? xform))
                    return false;

                uid = xform.ParentUid;
            }

            return false;
        }

        public void StopThrow(EntityUid uid, ThrownItemComponent thrownItemComponent)
        {
            if (HasComp<FrozenComponent>(uid)) // Goobstation
                return;

            if (TryComp<PhysicsComponent>(uid, out var physics))
            {
                _physics.SetBodyStatus(uid, physics, BodyStatus.OnGround);

                if (physics.Awake)
                    _broadphase.RegenerateContacts((uid, physics));
            }

            if (TryComp(uid, out FixturesComponent? manager))
            {
                var fixture = _fixtures.GetFixtureOrNull(uid, ThrowingFixture, manager: manager);

                if (fixture != null)
                {
                    _fixtures.DestroyFixture(uid, ThrowingFixture, fixture, manager: manager);
                }
            }

            var ev = new StopThrowEvent(thrownItemComponent.Thrower);
            RaiseLocalEvent(uid, ref ev);
            RemComp<ThrownItemComponent>(uid);
            // <Trauma> - tell clients to stop predicting physics once server finishes the throw
            if (_netMan.IsServer)
                RemComp<PredictedThrownItemComponent>(uid);
            // </Trauma>
        }

        public void LandComponent(EntityUid uid, ThrownItemComponent thrownItem, PhysicsComponent physics, bool playSound)
        {
            if (HasComp<FrozenComponent>(uid)) // Goobstation
                return;

            if (thrownItem.Landed || thrownItem.Deleted || _gravity.IsWeightless(uid) || Deleted(uid))
                return;

            thrownItem.Landed = true;

            // Assume it's uninteresting if it has no thrower. For now anyway.
            if (thrownItem.Thrower is not null)
                _adminLogger.Add(LogType.Landed, LogImpact.Low, $"{ToPrettyString(uid):entity} thrown by {ToPrettyString(thrownItem.Thrower.Value):thrower} landed.");

            _broadphase.RegenerateContacts((uid, physics));
            var landEvent = new LandEvent(thrownItem.Thrower, playSound);
            RaiseLocalEvent(uid, ref landEvent);
        }

        /// <summary>
        ///     Raises collision events on the thrown and target entities.
        /// </summary>
        public void ThrowCollideInteraction(ThrownItemComponent component, EntityUid thrown, EntityUid target)
        {
            if (TryComp<EmbeddableProjectileComponent>(thrown, out var embeddable) && embeddable.EmbeddedIntoUid != null)
                return;

            if (component.Thrower is not null) // Goob edit, add ThrowItemAttemptEvent + Logging
            {
                // Goob start
                _adminLogger.Add(LogType.ThrowHit, LogImpact.Low,
                    $"{ToPrettyString(component.Thrower.Value):thrower} is attempting to throw {ToPrettyString(thrown):thrown} targeting {ToPrettyString(target):target}.");

                var ev = new ThrowAttemptEvent(component.Thrower.Value, thrown, target);
                RaiseLocalEvent(thrown, ev);
                if (ev.Cancelled)
                    return;
                // Goob end.
                _adminLogger.Add(LogType.ThrowHit, LogImpact.Low,
                    $"{ToPrettyString(thrown):thrown} thrown by {ToPrettyString(component.Thrower.Value):thrower} hit {ToPrettyString(target):target}.");
            }

            var hitByEv = new ThrowHitByEvent(thrown, target, component);
            var doHitEv = new ThrowDoHitEvent(thrown, target, component);
            RaiseLocalEvent(target, ref hitByEv, true);
            RaiseLocalEvent(thrown, ref doHitEv, true);
        }

        public override void Update(float frameTime)
        {
            base.Update(frameTime);

            ProcessDeferredCollisions(); // Goob
            ProcessDeferredSleepStops(); // Goob

            var query = EntityQueryEnumerator<ThrownItemComponent, PhysicsComponent>();
            var frozenQuery = GetEntityQuery<FrozenComponent>(); // Goobstation
            while (query.MoveNext(out var uid, out var thrown, out var physics))
            {
                // If you remove this check verify slipping for other entities is networked properly.
                if (_netMan.IsClient && !physics.Predict)
                    continue;

                if (frozenQuery.HasComp(uid)) // Goobstation
                    continue;

                if (thrown.LandTime <= _gameTiming.CurTime)
                {
                    LandComponent(uid, thrown, physics, thrown.PlayLandSound);
                }

                var stopThrowTime = thrown.LandTime ?? thrown.ThrownTime;
                if (stopThrowTime <= _gameTiming.CurTime)
                {
                    StopThrow(uid, thrown);
                }
            }
        }
    }
}
