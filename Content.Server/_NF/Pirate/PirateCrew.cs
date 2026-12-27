// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Spawners.Components;

namespace Content.Server._NF.Pirate;

/// <summary>
/// Helpers for the pirate outpost crew.
/// </summary>
public static class PirateCrew
{
    /// <summary>
    /// Checks whether the entity is standing on a pirate outpost grid.
    /// </summary>
    public static bool IsOnPirateOutpost(EntityUid entity, IEntityManager entMan)
    {
        return entMan.TryGetComponent<TransformComponent>(entity, out var xform) &&
               xform.GridUid is { } grid &&
               entMan.HasComponent<PirateOutpostComponent>(grid);
    }

    /// <summary>
    /// Jobs that belong to the pirate outpost crew.
    /// </summary>
    public static bool IsPirateJob(string? jobPrototype) =>
        jobPrototype is "NFPirateCaptain" or "NFPirateFirstMate" or "NFPirate";
}
