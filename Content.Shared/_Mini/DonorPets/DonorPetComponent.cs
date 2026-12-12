// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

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
    /// Distance after which the pet is teleported back to the owner instead of pathfinding.
    /// </summary>
    [DataField]
    public float TeleportDistance = 20f;
}
