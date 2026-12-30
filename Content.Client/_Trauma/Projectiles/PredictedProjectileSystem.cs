// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Trauma.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared._Mono.SpaceArtillery;
using Content.Shared.Projectiles;
using Robust.Client.Physics;
using Robust.Client.Player;
using Robust.Shared.Physics.Systems;

namespace Content.Client._Trauma.Projectiles;

/// <summary>
/// Predicts physics for projectiles the player shot.
/// </summary>
public sealed class PredictedProjectileSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;

    private EntityQuery<PredictedShooterComponent> _shooterQuery;

    public override void Initialize()
    {
        base.Initialize();

        _shooterQuery = GetEntityQuery<PredictedShooterComponent>();

        SubscribeLocalEvent<ProjectileComponent, UpdateIsPredictedEvent>(OnUpdateIsPredicted);
        SubscribeLocalEvent<PredictedShooterComponent, ComponentStartup>(OnShooterStartup);
        SubscribeLocalEvent<ShipWeaponProjectileComponent, ComponentStartup>(OnShipProjectileStartup);
    }

    private void OnUpdateIsPredicted(Entity<ProjectileComponent> ent, ref UpdateIsPredictedEvent args)
    {
        // Ship projectiles are shot by a turret (not a player), so predict them on every client: at 150 m/s
        // 30 Hz state snapshots move them 5 m per tick, which otherwise renders as choppy jumps.
        if (HasComp<ShipWeaponProjectileComponent>(ent) && !HasComp<ShipHarpoonProjectileComponent>(ent))
        {
            args.IsPredicted = true;
            return;
        }

        // Goob - only predict our own shots, either the clientside one or the server's copy of it
        if (IsClientSide(ent) ||
            _shooterQuery.TryComp(ent, out var shooter) && shooter.Shooter == _player.LocalEntity)
        {
            args.IsPredicted = true;
        }
    }

    private void OnShooterStartup(Entity<PredictedShooterComponent> ent, ref ComponentStartup args)
    {
        // Goob - this runs while applying the state the server's projectile arrived in, before that frame's prediction.
        // So it gets simulated up to the predicted tick straight away instead of showing a frame of it back at the gun.
        _physics.UpdateIsPredicted(ent.Owner);
    }

    private void OnShipProjectileStartup(Entity<ShipWeaponProjectileComponent> ent, ref ComponentStartup args)
    {
        if (!HasComp<ShipHarpoonProjectileComponent>(ent))
            _physics.UpdateIsPredicted(ent.Owner);
    }
}
