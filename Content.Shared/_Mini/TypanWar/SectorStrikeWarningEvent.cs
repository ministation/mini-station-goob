// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Sent to players aboard a hostile shuttle that is trespassing in a green zone.
/// RemainingSeconds is zero when the warning is cancelled or the strike has landed.
/// </summary>
[Serializable, NetSerializable]
public sealed class SectorStrikeWarningEvent : EntityEventArgs
{
    public readonly float RemainingSeconds;

    public SectorStrikeWarningEvent(float remainingSeconds)
    {
        RemainingSeconds = remainingSeconds;
    }
}
