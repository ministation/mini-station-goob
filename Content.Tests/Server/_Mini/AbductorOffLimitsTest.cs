// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Shitmed.Antags.Abductor;
using NUnit.Framework;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class AbductorOffLimitsTest
{
    [TestCase("CentralCommandStation")]
    [TestCase("NanotrasenCentralCommand")]
    [TestCase("StandardTypanStation")]
    [TestCase("LavalandTribeStation")]
    public void OffLimitStationsAreRejected(string prototypeId)
    {
        Assert.That(AbductorSystem.IsOffLimitStationProto(prototypeId), Is.True);
    }

    [TestCase("StandardNanotrasenStation")]
    [TestCase("")]
    public void RegularStationsAreAllowed(string prototypeId)
    {
        Assert.That(AbductorSystem.IsOffLimitStationProto(prototypeId), Is.False);
    }

    [Test]
    public void MissingStationPrototypeIsAllowed()
    {
        Assert.That(AbductorSystem.IsOffLimitStationProto(null), Is.False);
    }
}
