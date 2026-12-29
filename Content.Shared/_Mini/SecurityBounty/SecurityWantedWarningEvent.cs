// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.SecurityBounty;

/// <summary>
/// Sent once to a player whose character just became wanted by security. The client shows
/// a two-line warning in the same font and color as the sector strike warning, then fades
/// it out like other captions. RemainingSeconds only fills the static duration text.
/// </summary>
[Serializable, NetSerializable]
public sealed class SecurityWantedWarningEvent : EntityEventArgs
{
    public readonly float RemainingSeconds;

    public SecurityWantedWarningEvent(float remainingSeconds)
    {
        RemainingSeconds = remainingSeconds;
    }
}
