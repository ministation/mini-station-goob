// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// A machine that turns ship weapon blueprint boards and stored materials into flatpacks.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShipWeaponFabricatorComponent : Component
{
    public const string BoardContainerId = "weapon_board";

    [ViewVariables]
    public Container BoardContainer = default!;

    [DataField, ViewVariables(VVAccess.ReadWrite)]
    public bool Fabricating;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), ViewVariables(VVAccess.ReadWrite), AutoNetworkedField]
    public TimeSpan FabricationEndTime;

    [DataField, AutoNetworkedField]
    public float FabricationDuration;
}

[Serializable, NetSerializable]
public enum ShipWeaponFabricatorVisuals : byte
{
    Fabricating,
}

[Serializable, NetSerializable]
public enum ShipWeaponFabricatorUiKey : byte
{
    Key,
}

/// <summary>
/// State sent to the fabricator UI: installed blueprint, fabrication progress and power.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipWeaponFabricatorBuiState : BoundUserInterfaceState
{
    public EntProtoId? Blueprint;
    public bool Fabricating;
    public TimeSpan FabricationEndTime;
    public bool Powered;

    public ShipWeaponFabricatorBuiState(EntProtoId? blueprint, bool fabricating, TimeSpan fabricationEndTime, bool powered)
    {
        Blueprint = blueprint;
        Fabricating = fabricating;
        FabricationEndTime = fabricationEndTime;
        Powered = powered;
    }
}

/// <summary>
/// Sent by the UI to eject the installed blueprint board.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipWeaponFabricatorEjectMessage : BoundUserInterfaceMessage
{
}
