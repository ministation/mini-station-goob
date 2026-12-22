// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

/// <summary>Grid-local shield center and impact angle in radians from +X.</summary>
[Serializable, NetSerializable]
public sealed class SectorDeflectorHitEvent : EntityEventArgs
{
    public readonly NetEntity Grid;
    public readonly Vector2 Center;
    public readonly float Radius;
    public readonly float Angle;
    public readonly bool Typan;

    public SectorDeflectorHitEvent(NetEntity grid, Vector2 center, float radius, float angle, bool typan)
    {
        Grid = grid;
        Center = center;
        Radius = radius;
        Angle = angle;
        Typan = typan;
    }
}
