// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Server._Mini.DailyRewards;
using Content.Shared._Mini.DailyRewards;
using NUnit.Framework;

namespace Content.Tests.Server._Mini;

[TestFixture]
public sealed class DailyRewardWeeklyCoinTest
{
    private static readonly DateTime Now = new(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public void FirstClaimIsDue()
    {
        Assert.That(DailyRewardSystem.IsWeeklyCoinDue(new DailyRewardComponent(), null, Now), Is.True);
    }

    [Test]
    public void WaitsFullWeek()
    {
        var component = new DailyRewardComponent();

        Assert.That(DailyRewardSystem.IsWeeklyCoinDue(component, Now.AddDays(-6), Now), Is.False);
        Assert.That(DailyRewardSystem.IsWeeklyCoinDue(component, Now.AddDays(-7), Now), Is.True);
    }

    [Test]
    public void MaxStreakDayStillPaysWeekly()
    {
        var component = new DailyRewardComponent();

        Assert.That(DailyRewardSystem.GetClaimTokenAmount(component, component.MaxStreak, true), Is.EqualTo(1));
    }

    [Test]
    public void DisabledWeeklyCoinIsNotDue()
    {
        var component = new DailyRewardComponent { BaseRewardAmount = 0 };

        Assert.That(DailyRewardSystem.IsWeeklyCoinDue(component, null, Now), Is.False);
    }

    [Test]
    public void SavedDateRoundTrips()
    {
        var encoded = DailyRewardSystem.EncodeUnixSeconds(Now);

        Assert.That(DailyRewardSystem.DecodeUnixSeconds(encoded), Is.EqualTo(Now));
    }
}
