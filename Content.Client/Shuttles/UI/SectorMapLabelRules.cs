// SPDX-License-Identifier: MIT

using Content.Shared._Mini.TypanWar;
using Robust.Shared.Maths;

namespace Content.Client.Shuttles.UI;

/// <summary>
/// Keeps sector labels single per grid and colored by faction instead of default IFF gold.
/// </summary>
public static class SectorMapLabelRules
{
    public static bool ShouldDrawIffLabel(bool hideMarker, bool showIFF, string? labelName, bool hasSectorMarker)
    {
        return !hideMarker && showIFF && labelName != null && !hasSectorMarker;
    }

    public static Color GetMapGridLabelColor(Color iffColor, SectorStationSideComponent? side, bool sectorActive)
    {
        if (!sectorActive || side == null)
            return iffColor;

        if (side.PirateOnly)
            return SectorZoneStyles.GetColor(SectorZoneKind.Special);

        return side.Side == TypanWarSide.Nanotrasen ? TypanWarColors.Nanotrasen : TypanWarColors.Typan;
    }
}
