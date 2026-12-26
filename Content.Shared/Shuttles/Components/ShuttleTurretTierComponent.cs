// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Components;

/// <summary>
///     Armament upgrade tier of a shuttle turret. Ships without this component use tier 1.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShuttleTurretTierComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Tier = 1;
}

[Serializable, NetSerializable]
public enum ShuttleTurretTierVisuals : byte
{
    Tier,
}
