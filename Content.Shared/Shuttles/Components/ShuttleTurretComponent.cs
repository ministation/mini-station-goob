// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShuttleTurretComponent : Component
{
    public const float DefaultRange = 200f;

    /// <summary>
    ///     Maximum distance at which this turret can engage a target, in meters.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float Range = DefaultRange;

    /// <summary>
    ///     Absolute reduction of the vessel's maximum linear velocity while this turret is anchored, in m/s.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SpeedPenalty = 0.5f;
}

[Serializable, NetSerializable]
public enum ShuttleTurretVisuals : byte
{
    Bearing,
}
