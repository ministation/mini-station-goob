// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// A zone boundary pair around one station or outpost anchor: the inner circle is the
/// anchor zone edge (green or special, gray for trade centers), the outer circle is the
/// gray zone edge. Anchors without a gray ring (Taipan and the pirate outpost) repeat the
/// inner radius as the outer one.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct SectorZoneCircle(
    MapId Map,
    Vector2 Center,
    float InnerRadius,
    float OuterRadius,
    SectorZoneKind Kind);
