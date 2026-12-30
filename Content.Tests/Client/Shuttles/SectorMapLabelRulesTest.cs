// SPDX-License-Identifier: MIT

using Content.Client.Shuttles.UI;
using Content.Shared._Mini.TypanWar;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client.Shuttles;

[TestFixture]
public sealed class SectorMapLabelRulesTest
{
    [Test]
    public void SectorMarkerSuppressesDuplicateGridIffLabel()
    {
        Assert.That(SectorMapLabelRules.ShouldDrawIffLabel(false, true, "Аванпост СБ", false), Is.True);
        Assert.That(SectorMapLabelRules.ShouldDrawIffLabel(false, true, "Аванпост СБ", true), Is.False,
            "Grid covered by a sector marker must not draw a second IFF label");
        Assert.That(SectorMapLabelRules.ShouldDrawIffLabel(true, true, "Аванпост СБ", false), Is.False);
        Assert.That(SectorMapLabelRules.ShouldDrawIffLabel(false, false, "Аванпост СБ", false), Is.False);
        Assert.That(SectorMapLabelRules.ShouldDrawIffLabel(false, true, null, false), Is.False);
    }

    [Test]
    public void MapLabelsUseFactionColorsInsteadOfDefaultGold()
    {
        var ntOutpost = new SectorStationSideComponent { Side = TypanWarSide.Nanotrasen, HideOnRadar = true };
        var typanOutpost = new SectorStationSideComponent { Side = TypanWarSide.Typan, HideOnRadar = true };
        var pirateOutpost = new SectorStationSideComponent { Side = TypanWarSide.Nanotrasen, HideOnRadar = true, PirateOnly = true };

        Assert.That(SectorMapLabelRules.GetMapGridLabelColor(Color.Gold, ntOutpost, true), Is.EqualTo(TypanWarColors.Nanotrasen));
        Assert.That(SectorMapLabelRules.GetMapGridLabelColor(Color.Gold, typanOutpost, true), Is.EqualTo(TypanWarColors.Typan));
        Assert.That(SectorMapLabelRules.GetMapGridLabelColor(Color.Gold, pirateOutpost, true),
            Is.EqualTo(SectorZoneStyles.GetColor(SectorZoneKind.Special)));
        Assert.That(SectorMapLabelRules.GetMapGridLabelColor(Color.Gold, null, true), Is.EqualTo(Color.Gold));
        Assert.That(SectorMapLabelRules.GetMapGridLabelColor(Color.Gold, ntOutpost, false), Is.EqualTo(Color.Gold));
    }
}
