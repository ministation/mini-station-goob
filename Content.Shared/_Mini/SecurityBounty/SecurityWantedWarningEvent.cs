// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.SecurityBounty;

/// <summary>
/// Sent to a player whose character just became wanted by security. The client shows a
/// two-line warning in the same font and color as the sector strike warning, with a live
/// countdown of the remaining wanted time. Paused keeps the countdown frozen while the
/// suspect stays inside the wanted sector zone.
/// </summary>
[Serializable, NetSerializable]
public sealed class SecurityWantedWarningEvent : EntityEventArgs
{
    public readonly float RemainingSeconds;
    public readonly bool Paused;

    public SecurityWantedWarningEvent(float remainingSeconds, bool paused)
    {
        RemainingSeconds = remainingSeconds;
        Paused = paused;
    }
}
