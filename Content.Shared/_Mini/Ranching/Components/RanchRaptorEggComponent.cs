// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared._Mini.Ranching.Components;

/// <summary>
/// Marks a ranching egg that a raptor rooster can fertilize.
/// Named differently from the Lavaland RaptorEgg component because component names must be unique.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RanchRaptorEggComponent : Component;
