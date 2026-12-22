// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

/// <summary>Grid-local shield center and impact angle in radians from +X.</summary>
[Serializable, NetSerializable]
public sealed class SectorDeflectorHitEvent(NetEntity grid, Vector2 center, float radius, float angle, bool typan) : EntityEventArgs
{
    public NetEntity Grid { get; } = grid;
    public Vector2 Center { get; } = center;
    public float Radius { get; } = radius;
    public float Angle { get; } = angle;
    public bool Typan { get; } = typan;
}
