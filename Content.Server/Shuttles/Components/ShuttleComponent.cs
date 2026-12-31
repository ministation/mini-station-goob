// SPDX-License-Identifier: MIT

using System.Numerics;
using Content.Shared._NF.Shuttles.Events;

namespace Content.Server.Shuttles.Components
{
    [RegisterComponent]
    public sealed partial class ShuttleComponent : Component
    {
        [ViewVariables]
        public bool Enabled = true;

        [ViewVariables]
        public Vector2[] CenterOfThrust = new Vector2[4];

        /// <summary>
        /// Thrust gets multiplied by this value if it's for braking. Engine tier also boosts
        /// braking because braking uses the effective thrust below.
        /// </summary>
        public const float BrakeCoefficient = 2f;

        /// <summary>
        /// Baseline handling bonus applied to every shuttle, on top of the engine tier.
        /// </summary>
        public const float BaseManeuverability = 1.25f;

        /// <summary>
        /// Maximum velocity for a stock shuttle without engine upgrades.
        /// </summary>
        public const float DefaultMaxLinearVelocity = 20f;

        /// <summary>
        /// Maximum velocity.
        /// </summary>
        [ViewVariables(VVAccess.ReadWrite)]
        public float BaseMaxLinearVelocity = DefaultMaxLinearVelocity;

        /// <summary>
        /// Runtime-only total speed reduction from anchored ship guns, in m/s.
        /// Recalculated by ShuttleTurretLoadSystem.
        /// </summary>
        [ViewVariables]
        public float TurretSpeedPenalty;

        /// <summary>
        /// Effective maximum linear velocity after the anchored gun penalty.
        /// </summary>
        public float GetMaxLinearVelocity() => MathF.Max(1f, BaseMaxLinearVelocity - TurretSpeedPenalty);

        /// <summary>
        /// Base angular velocity cap before the engine tier multiplier.
        /// </summary>
        public const float BaseMaxAngularVelocity = 4f;

        /// <summary>
        /// Engine tier handling multiplier, synced from the grid's ShipyardDriveComponent.
        /// </summary>
        [ViewVariables]
        public float DriveManeuverability = 1f;

        /// <summary>
        /// Total handling multiplier: baseline bonus times engine tier bonus.
        /// </summary>
        public float Maneuverability => BaseManeuverability * DriveManeuverability;

        /// <summary>
        /// Maximum angular velocity, raised by the engine tier.
        /// </summary>
        public float MaxAngularVelocity => BaseMaxAngularVelocity * DriveManeuverability;

        /// <summary>
        /// The cached thrust available for each cardinal direction
        /// </summary>
        [ViewVariables]
        public readonly float[] LinearThrust = new float[4];

        /// <summary>
        /// The thrusters contributing to each direction for impulse.
        /// </summary>
        // No touchy
        public readonly List<EntityUid>[] LinearThrusters = new List<EntityUid>[]
        {
            new(),
            new(),
            new(),
            new(),
        };

        /// <summary>
        /// The thrusters contributing to the angular impulse of the shuttle.
        /// </summary>
        public readonly List<EntityUid> AngularThrusters = new();

        [ViewVariables]
        public float AngularThrust = 0f;

        /// <summary>
        /// Linear thrust with the current handling multiplier applied.
        /// </summary>
        public float GetLinearThrust(int index) => LinearThrust[index] * Maneuverability;

        /// <summary>
        /// Angular thrust with the current handling multiplier applied.
        /// </summary>
        public float GetAngularThrust() => AngularThrust * Maneuverability;

        /// <summary>
        /// A bitmask of all the directions we are considered thrusting.
        /// </summary>
        [ViewVariables]
        public DirectionFlag ThrustDirections = DirectionFlag.None;

        /// <summary>
        /// Base damping modifier applied to the shuttle's physics component when not in FTL.
        /// </summary>
        [DataField]
        public float BodyModifier = 0.5f;

        /// <summary>
        /// Final Damping Modifier for a shuttle.
        /// This value is set to 0 during FTL. And to BodyModifier when not in FTL.
        /// </summary>
        [DataField]
        public float DampingModifier;

        /// <summary>
        /// Optional override for the FTL cooldown for this shuttle.
        /// If not null, then the value will be used instead of the shuttle.cooldown CCVar.
        /// </summary>
        [DataField]
        public TimeSpan? FTLCooldownOverride = null;

        /// <summary>
        /// Frontier
        /// Contains info about BodyModifiers for all Dampening modes.
        /// </summary>
        [DataField]
        public Dictionary<InertiaDampeningMode, float> DampingModifiers = new()
        {
            [InertiaDampeningMode.Cruise] = 0f,
            [InertiaDampeningMode.Dampen] = 0.5f,
            [InertiaDampeningMode.Anchor] = 2f,
            [InertiaDampeningMode.None] = 0.5f, // Normally unobtainable
        };
    }
}
