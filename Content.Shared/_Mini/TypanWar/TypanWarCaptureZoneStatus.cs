// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

[Serializable, NetSerializable]
public readonly struct TypanWarCaptureZoneStatus
{
    public readonly string ZoneLabel;
    public readonly string ZoneDisplayName;
    public readonly string ZoneLocaleKey;
    public readonly TypanWarCaptureOwner Owner;
    public readonly TypanWarCaptureOwner HomeFaction;
    /// <summary>Null for a secure zone, Neutral for a tie, otherwise the advancing faction.</summary>
    public readonly TypanWarCaptureOwner? Pressure;
    public readonly float CaptureProgress;
    public readonly bool Active;
    public readonly float WorldX;
    public readonly float WorldY;

    public TypanWarCaptureZoneStatus(
        string zoneLabel,
        string zoneDisplayName,
        string zoneLocaleKey,
        TypanWarCaptureOwner owner,
        TypanWarCaptureOwner homeFaction,
        TypanWarCaptureOwner? pressure,
        float captureProgress,
        bool active,
        float worldX = 0,
        float worldY = 0)
    {
        ZoneLabel = zoneLabel;
        ZoneDisplayName = zoneDisplayName;
        ZoneLocaleKey = zoneLocaleKey;
        Owner = owner;
        HomeFaction = homeFaction;
        Pressure = pressure;
        CaptureProgress = captureProgress;
        Active = active;
        WorldX = worldX;
        WorldY = worldY;
    }
}
