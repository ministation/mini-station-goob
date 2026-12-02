// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._EinsteinEngines.Silicon.Components;
using Content.Shared.Silicons.Borgs.Components;

namespace Content.Goobstation.Shared.Xenobiology;

/// <summary>
/// Helpers for deciding what slimes are allowed to consume.
/// </summary>
public static class SlimeFoodHelper
{
    /// <summary>
    /// Returns true if the target is a silicon mob (cyborg, IPC, bot, etc.) and should not be eaten.
    /// </summary>
    public static bool IsSiliconTarget(EntityUid uid, IEntityManager entMan) =>
        entMan.HasComponent<SiliconComponent>(uid)
        || entMan.HasComponent<BorgChassisComponent>(uid);
}
