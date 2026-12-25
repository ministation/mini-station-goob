// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Client._Mini.TypanWar;
using NUnit.Framework;

namespace Content.Tests.Client._Mini.TypanWar;

[TestFixture]
public sealed class SectorDeflectorArcGeometryTest
{
    [Test]
    public void ContactEnvelopeIsZeroAtWallAndDecaysAway()
    {
        Assert.That(SectorDeflectorArcGeometry.ContactEnvelope(0f), Is.EqualTo(0f));
        Assert.That(SectorDeflectorArcGeometry.ContactEnvelope(float.PositiveInfinity), Is.EqualTo(0f));
        Assert.That(SectorDeflectorArcGeometry.ContactEnvelope(SectorDeflectorArcGeometry.ContactScale),
            Is.EqualTo(1f).Within(1e-4f));
        Assert.That(SectorDeflectorArcGeometry.ContactEnvelope(SectorDeflectorArcGeometry.ContactScale * 5f),
            Is.LessThan(0.1f));
    }

    [Test]
    public void ContactSamplesUseNearestSolidSampleOnEitherSide()
    {
        // Indices 1 and 5 are wall contacts, 2..4 are open space.
        var solid = new bool[] { false, true, false, false, false, true, false };
        var distance = new float[solid.Length];
        var contactAngle = new float[solid.Length];
        SectorDeflectorArcGeometry.FindContactSamples(solid, 0.25f, 0.1f, 0.5f, distance, contactAngle);

        Assert.That(distance[2], Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(contactAngle[2], Is.EqualTo(0.35f).Within(1e-5f));
        // Equidistant from both contacts, the left one wins.
        Assert.That(distance[3], Is.EqualTo(1.0f).Within(1e-5f));
        Assert.That(contactAngle[3], Is.EqualTo(0.35f).Within(1e-5f));
        Assert.That(distance[4], Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(contactAngle[4], Is.EqualTo(0.75f).Within(1e-5f));
        // Arc ends are still adjacent to the nearest wall contact.
        Assert.That(distance[0], Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(contactAngle[0], Is.EqualTo(0.35f).Within(1e-5f));
        Assert.That(distance[6], Is.EqualTo(0.5f).Within(1e-5f));
        Assert.That(contactAngle[6], Is.EqualTo(0.75f).Within(1e-5f));
        // Solid samples themselves never wobble.
        Assert.That(float.IsPositiveInfinity(distance[1]), Is.True);
        Assert.That(float.IsPositiveInfinity(distance[5]), Is.True);
    }

    [Test]
    public void AllOpenArcHasNoContacts()
    {
        var solid = new bool[] { false, false, false, false };
        var distance = new float[solid.Length];
        var contactAngle = new float[solid.Length];
        SectorDeflectorArcGeometry.FindContactSamples(solid, 0f, 0.1f, 0.3f, distance, contactAngle);
        for (var i = 0; i < solid.Length; i++)
        {
            Assert.That(float.IsPositiveInfinity(distance[i]), Is.True);
            Assert.That(contactAngle[i], Is.EqualTo(0f));
        }
    }
}
