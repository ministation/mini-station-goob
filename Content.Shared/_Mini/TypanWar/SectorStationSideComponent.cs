// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.GameStates;

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Side of a station or its home grid in the sector mode. Only the same side may see it on radar.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class SectorStationSideComponent : Component
{
    /// <summary>
    /// Registered shuttles are detected only within this distance (tiles) of the observer.
    /// </summary>
    public const float ShuttleDetectionRange = 1000f;

    [DataField, AutoNetworkedField]
    public TypanWarSide Side;

    /// <summary>
    /// False for registered shuttles: they carry a side for the observer,
    /// but stay visible on radars of both sides.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool HideOnRadar = true;

    /// <summary>
    /// Pirate outpost grids are hidden from everyone except pirates, regardless of the side.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PirateOnly;
}
