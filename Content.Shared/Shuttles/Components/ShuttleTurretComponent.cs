// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Components;

[RegisterComponent]
public sealed partial class ShuttleTurretComponent : Component
{
    public const float Range = 200f;
}

[Serializable, NetSerializable]
public enum ShuttleTurretVisuals : byte
{
    Bearing,
}
