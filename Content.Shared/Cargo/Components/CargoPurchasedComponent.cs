// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.Cargo.Components;

/// <summary>
/// Marks goods spawned by a cargo order. They sell at base price (no market swing)
/// and must not merge with regular stock, otherwise buying crates and reselling could be arbitraged.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CargoPurchasedComponent : Component;
