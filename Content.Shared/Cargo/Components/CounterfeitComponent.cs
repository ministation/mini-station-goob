// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.Cargo.Components;

/// <summary>
/// Marks an entity as counterfeit cash. Real money systems must reject it instead of
/// treating it as valid currency.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CounterfeitComponent : Component
{
}
