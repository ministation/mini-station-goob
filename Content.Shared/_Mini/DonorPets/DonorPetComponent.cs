// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameObjects;

namespace Content.Shared._Mini.DonorPets;

/// <summary>
/// Marks a donor pet and remembers which body it follows.
/// </summary>
[RegisterComponent]
public sealed partial class DonorPetComponent : Component
{
    [ViewVariables]
    public EntityUid Owner;

    /// <summary>
    /// Distance after which the pet is teleported back to the owner instead of pathfinding,
    /// like Terraria pets catching up when they fall behind.
    /// </summary>
    [DataField]
    public float TeleportDistance = 10f;
}
