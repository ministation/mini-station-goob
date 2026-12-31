// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// Shipboard harpoon launcher. Fired manually from the shuttle console combat panel,
/// never by the automatic turret salvo. Pulls the ship its projectile latches onto toward the firing ship.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShipHarpoonComponent : Component
{
    /// <summary>Absolute reduction of the vessel's maximum linear velocity while anchored, in m/s.</summary>
    [DataField, AutoNetworkedField]
    public float SpeedPenalty = 0.5f;

    /// <summary>Maximum distance from the harpoon to a target to fire it.</summary>
    [DataField]
    public float Range = 120f;

    /// <summary>The cable snaps when the ships drift further apart than this.</summary>
    [DataField]
    public float BreakDistance = 160f;

    /// <summary>Pull stops reeling once hull centers are this close so ships can dock instead of grinding together.</summary>
    [DataField]
    public float StopDistance = 12f;

    /// <summary>Maximum reeling speed toward the firing ship in m/s.</summary>
    [DataField]
    public float ReelSpeed = 14f;

    /// <summary>How fast the pulled ship's velocity converges on the reeling velocity, in m/s^2.</summary>
    [DataField]
    public float ReelAcceleration = 16f;

    /// <summary>Seconds after which a latched harpoon releases on its own.</summary>
    [DataField]
    public float TetherDuration = 60f;

    // Server-only handoff from OnHarpoonMessage to OnHarpoonAmmoShot during synchronous AttemptShoot.
    [ViewVariables]
    public EntityUid? PendingTarget;
}
