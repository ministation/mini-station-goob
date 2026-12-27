// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// A machine that turns ship weapon blueprint boards and stored materials into flatpacks.
/// </summary>
[RegisterComponent]
public sealed partial class ShipWeaponFabricatorComponent : Component
{
    public const string BoardContainerId = "weapon_board";

    [ViewVariables]
    public Container BoardContainer = default!;

    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public bool Fabricating;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan FabricationEndTime;
}

[Serializable, NetSerializable]
public enum ShipWeaponFabricatorVisuals : byte
{
    Fabricating,
}
