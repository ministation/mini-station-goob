// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.VendingMachines;

/// <summary>
/// Marks an item dispensed by a vending machine. Cargo must not buy vended stock back,
/// and stack merging must not strip or copy this marker.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VendedItemComponent : Component
{
}
