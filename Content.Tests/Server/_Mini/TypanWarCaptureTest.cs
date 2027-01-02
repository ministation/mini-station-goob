// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server._Mini.TypanWar;
using Content.Shared._Mini.TypanWar;
using NUnit.Framework;
using static Content.Shared._Mini.TypanWar.TypanWarCaptureOwner;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class TypanWarCaptureTest
{
    [TestCase(Neutral, 0, 0, null)]
    [TestCase(Nanotrasen, 0, 0, null)]
    [TestCase(Typan, 1, 2, null)]
    [TestCase(Nanotrasen, 2, 1, null)]
    [TestCase(Typan, 1, 1, Neutral)]
    [TestCase(Neutral, 2, 2, Neutral)]
    [TestCase(Neutral, 1, 0, Nanotrasen)]
    [TestCase(Nanotrasen, 0, 1, Typan)]
    [TestCase(Typan, 2, 1, Nanotrasen)]
    public void ZonePressure(TypanWarCaptureOwner owner, int nt, int typan, TypanWarCaptureOwner? expected)
    {
        Assert.That(TypanWarCaptureZoneSystem.GetPressure(owner, nt, typan), Is.EqualTo(expected));
    }
}
