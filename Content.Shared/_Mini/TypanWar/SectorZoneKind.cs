// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Utility;

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Sector rules zone: green around station and outpost shields or on protected grids except
/// trade centers, special around Taipan and the pirate outpost, gray around trade centers
/// and within shuttle detection range of any other station or outpost shield, red farther away.
/// Taipan and the pirate outpost only have their special zone and no gray around them.
/// </summary>
public enum SectorZoneKind : byte
{
    Green,
    Special,
    Gray,
    Red,
}

/// <summary>
/// Shared colors and localization keys for sector zones, used by the radar, the map,
/// the caption overlay and the server-side location captions.
/// </summary>
public static class SectorZoneStyles
{
    public static Color GetColor(SectorZoneKind zone) => zone switch
    {
        SectorZoneKind.Green => Color.FromHex("#4CD964"),
        SectorZoneKind.Special => Color.FromHex("#FACC15"),
        SectorZoneKind.Gray => Color.FromHex("#B0B0B0"),
        _ => Color.FromHex("#FF5A5A"),
    };

    public static string TitleLoc(SectorZoneKind zone) => zone switch
    {
        SectorZoneKind.Green => "sector-zone-name-green",
        SectorZoneKind.Special => "sector-zone-name-special",
        SectorZoneKind.Gray => "sector-zone-name-gray",
        _ => "sector-zone-name-red",
    };

    public static string DescriptionLoc(SectorZoneKind zone) => zone switch
    {
        SectorZoneKind.Green => "sector-zone-desc-green",
        SectorZoneKind.Special => "sector-zone-desc-special",
        SectorZoneKind.Gray => "sector-zone-desc-gray",
        _ => "sector-zone-desc-red",
    };
}
