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

    public readonly Robust.Shared.Map.MapId Map;
    public readonly Vector2 WorldCenter;
    public readonly float WorldAngle;
    public readonly bool Shuttle;
    public readonly NetEntity Grid;
    public readonly Vector2 Center;
    public readonly float Radius;
    public readonly float Angle;
    public readonly bool Typan;
    public readonly bool Outpost;
    public readonly float ArcScale;

    public SectorDeflectorHitEvent(NetEntity grid, Vector2 center, float radius, float angle, bool typan, bool outpost, float arcScale,
        Robust.Shared.Map.MapId map = default, Vector2 worldCenter = default, float worldAngle = 0f, bool shuttle = false)
    {
        Map = map;
        WorldCenter = worldCenter;
        WorldAngle = worldAngle;
        Shuttle = shuttle;
        Grid = grid;
        Center = center;
        Radius = radius;
        Angle = angle;
        Typan = typan;
        Outpost = outpost;
        ArcScale = arcScale;
    }
}

[Serializable, NetSerializable]
public sealed class SectorDeflectorFieldEvent(SectorDeflectorHitEvent field) : EntityEventArgs
{
    public readonly SectorDeflectorHitEvent Field = field;
}
