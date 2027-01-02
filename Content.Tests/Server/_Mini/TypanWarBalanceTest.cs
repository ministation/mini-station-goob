// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Server._Mini.TypanWar;
using Content.Shared._Mini.TypanWar;
using NUnit.Framework;
using static Content.Shared._Mini.TypanWar.TypanWarSide;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class TypanWarBalanceTest
{
    [TestCase(0, 0, 2, 0, 0)]
    [TestCase(20, 0, 2, 2, 0)]
    [TestCase(0, 20, 2, 0, 2)]
    [TestCase(15, 5, 2, 10, 5)]
    [TestCase(5, 15, 2, 5, 10)]
    [TestCase(10, 10, 2, 10, 10)]
    [TestCase(10, 10, 1, 10, 10)]
    [TestCase(16, 4, 2, 8, 4)]
    [TestCase(4, 16, 2, 4, 8)]
    [TestCase(1, 10, 2, 1, 2)]
    public void RoundstartLimitsStayWithinRatio(int nt, int typan, int ratio, int expectedNt, int expectedTypan)
    {
        var limits = TypanWarBalanceSystem.CalculateRoundstartLimits(nt, typan, ratio);

        Assert.That(limits, Is.EqualTo((expectedNt, expectedTypan)));
        Assert.That(limits.Nt, Is.LessThanOrEqualTo(nt));
        Assert.That(limits.Typan, Is.LessThanOrEqualTo(typan));

        if (limits.Nt > 0)
            Assert.That(limits.Nt, Is.LessThanOrEqualTo(ratio * Math.Max(limits.Typan, 1)));

        if (limits.Typan > 0)
            Assert.That(limits.Typan, Is.LessThanOrEqualTo(ratio * Math.Max(limits.Nt, 1)));

        if (nt > 0 && typan > 0)
            Assert.That(limits.Nt == nt || limits.Typan == typan, Is.True, "one side keeps all its players");
    }

    [TestCase(Nanotrasen, 4, 2, 2, false)]
    [TestCase(Nanotrasen, 2, 2, 2, true)]
    [TestCase(Typan, 2, 4, 2, false)]
    [TestCase(Typan, 2, 2, 2, true)]
    [TestCase(Nanotrasen, 0, 0, 2, true)]
    [TestCase(Typan, 0, 0, 2, true)]
    [TestCase(Nanotrasen, 0, 10, 2, true)]
    [TestCase(Typan, 10, 0, 2, true)]
    [TestCase(Nanotrasen, 5, 5, 1, false)]
    [TestCase(Typan, 5, 5, 1, false)]
    [TestCase(Nanotrasen, 5, 6, 1, true)]
    public void LateJoinRespectsRatio(TypanWarSide side, int nt, int typan, int ratio, bool expected)
    {
        Assert.That(TypanWarBalanceSystem.CanJoinSide(side, nt, typan, ratio), Is.EqualTo(expected));
    }

    [TestCase("TypanPatrol", Typan)]
    [TestCase("TypanBorg", Typan)]
    [TestCase("SecurityOfficer", Nanotrasen)]
    [TestCase("BlueshieldOfficer", Nanotrasen)]
    public void JobClassificationMatchesSide(string jobId, TypanWarSide expected)
    {
        Assert.That(TypanWarJobs.GetSide(jobId), Is.EqualTo(expected));
    }

    [TestCase("OperatorCentcom")]
    [TestCase("CentralCommandAssistant")]
    [TestCase("SpecialOfficer")]
    [TestCase("MedicCentcom")]
    [TestCase("SecurityOfficerCentcom")]
    public void CentCommJobsAreNeutral(string jobId)
    {
        Assert.That(TypanWarJobs.GetSide(jobId), Is.Null);
    }
}
