// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mono.SpaceArtillery;
using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Events;
using Content.Shared.Physics;
using Content.Shared.Shuttles.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Physics.Events;
using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Systems
{
    public abstract class SharedShuttleConsoleSystem : EntitySystem
    {
        [Dependency] protected readonly ActionBlockerSystem ActionBlockerSystem = default!;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PilotComponent, UpdateCanMoveEvent>(HandleMovementBlock);
            SubscribeLocalEvent<PilotComponent, ComponentStartup>(OnStartup);
            SubscribeLocalEvent<PilotComponent, ComponentShutdown>(HandlePilotShutdown);
            SubscribeLocalEvent<ShuttleTurretComponent, AmmoShotEvent>(OnTurretShot);
            SubscribeLocalEvent<ShipWeaponProjectileComponent, PreventCollideEvent>(OnShellCollision);
        }

        private void OnTurretShot(EntityUid uid, ShuttleTurretComponent turret, AmmoShotEvent args)
        {
            foreach (var projectile in args.FiredProjectiles)
            {
                if (!TryComp<ShipWeaponProjectileComponent>(projectile, out var shell))
                    continue;

                shell.LaunchGrid = GetNetEntity(Transform(uid).GridUid);
                Dirty(projectile, shell);
            }
        }

        // Deck guns fire above their own hull, not through other ships or stations.
        // People, consoles, machines and furniture on the same grid still block shells.
        private void OnShellCollision(EntityUid uid, ShipWeaponProjectileComponent shell, ref PreventCollideEvent args)
        {
            if (args.Cancelled || shell.LaunchGrid is not { } grid ||
                GetNetEntity(Transform(args.OtherEntity).GridUid) != grid)
            {
                return;
            }

            var layer = args.OtherFixture.CollisionLayer;
            // Only hull fixtures keep the old pass-through: walls, windows, grilles, airlocks and flimsy barriers.
            if (layer == (int) CollisionGroup.WallLayer ||
                layer == (int) CollisionGroup.GlassLayer ||
                layer == (int) CollisionGroup.AirlockLayer ||
                layer == (int) CollisionGroup.GlassAirlockLayer ||
                layer == (int) CollisionGroup.FlimsyLayer)
            {
                args.Cancelled = true;
            }
        }

        [Serializable, NetSerializable]
        protected sealed class PilotComponentState : ComponentState
        {
            public NetEntity? Console { get; }

            public PilotComponentState(NetEntity? uid)
            {
                Console = uid;
            }
        }

        protected virtual void HandlePilotShutdown(EntityUid uid, PilotComponent component, ref ComponentShutdown args)
        {
            ActionBlockerSystem.UpdateCanMove(uid);
        }

        private void OnStartup(EntityUid uid, PilotComponent component, ComponentStartup args)
        {
            ActionBlockerSystem.UpdateCanMove(uid);
        }

        private void HandleMovementBlock(EntityUid uid, PilotComponent component, UpdateCanMoveEvent args)
        {
            if (component.LifeStage > ComponentLifeStage.Running)
                return;
            if (component.Console == null)
                return;

            args.Cancel();
        }
    }
}
