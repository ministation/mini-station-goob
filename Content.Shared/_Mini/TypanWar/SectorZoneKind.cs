// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Sector rules zone: green around station and outpost shields or on protected grids,
/// gray within shuttle detection range of a station shield, red farther away.
/// </summary>
public enum SectorZoneKind : byte
{
    Green,
    Gray,
    Red,
}
