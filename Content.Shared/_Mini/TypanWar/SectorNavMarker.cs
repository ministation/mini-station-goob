// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

public enum SectorNavMarkerKind : byte
{
    /// <summary>Own home station, shown on the long-range radar.</summary>
    Station = 0,
    /// <summary>Shared distress signal, visible to both sides.</summary>
    Distress = 1,
    /// <summary>A registered shuttle detected within the shuttle detection range.</summary>
    Shuttle = 2,
}

/// <summary>
/// A long-range radar marker calculated on the server for one observer.
/// Foreign stations are never included in the list.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct SectorNavMarker(
    string Name,
    Vector2 Position,
    Color Color,
    SectorNavMarkerKind Kind,
    NetEntity? Grid = null);