// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

/// <summary>Grid-local shield center, impact angle in radians from +X, and arc scale for the hit object.</summary>
[Serializable, NetSerializable]
public sealed class SectorDeflectorHitEvent : EntityEventArgs
{
    public const float BaseHalfAngle = 0.30f;
    public const float BaseFeatherAngle = 0.35f;
    public const float BaseTotalHalfAngle = BaseHalfAngle + BaseFeatherAngle;

    /// <summary>Raw sRGB tint for deflector radar rings, matching SectorDeflectorOverlaySystem's palette.</summary>
    public static Color GetShieldColor(bool typan, bool outpost, bool pirate = false) =>
        pirate ? new Color(1f, 0.84f, 0.18f)
            : typan ? new Color(1f, 0.24f, 0.17f)
            : outpost ? new Color(0.26f, 1f, 0.56f) : new Color(0.18f, 0.74f, 1f);

    public readonly Robust.Shared.Map.MapId Map;
    public readonly Vector2 WorldCenter;
    public readonly float WorldAngle;
    public readonly bool Shuttle;
    public readonly bool Broken;
    public readonly NetEntity Grid;
    public readonly Vector2 Center;
    public readonly float Radius;
    public readonly float Angle;
    public readonly bool Typan;
    public readonly bool Outpost;
    public readonly bool Pirate;
    public readonly float ArcScale;

    public SectorDeflectorHitEvent(NetEntity grid, Vector2 center, float radius, float angle, bool typan, bool outpost, float arcScale,
        Robust.Shared.Map.MapId map = default, Vector2 worldCenter = default, float worldAngle = 0f, bool shuttle = false, bool pirate = false,
        bool broken = false)
    {
        Map = map;
        WorldCenter = worldCenter;
        WorldAngle = worldAngle;
        Shuttle = shuttle;
        Broken = broken;
        Grid = grid;
        Center = center;
        Radius = radius;
        Angle = angle;
        Typan = typan;
        Outpost = outpost;
        Pirate = pirate;
        ArcScale = arcScale;
    }
}

[Serializable, NetSerializable]
public sealed class SectorDeflectorFieldEvent(SectorDeflectorHitEvent field) : EntityEventArgs
{
    public readonly SectorDeflectorHitEvent Field = field;
}
