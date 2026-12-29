// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// Active harpoon cable attached to the target grid (component owner). One active tether per target ship.
/// Networked so clients can draw the cable between the two ships.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShipHarpoonTetherComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid SourceHarpoon;

    [DataField, AutoNetworkedField]
    public EntityUid SourceGrid;

    // Server-only expiry.
    [ViewVariables]
    public TimeSpan ExpiresAt;
}
