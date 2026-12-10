// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Shared._Mini.RoleUnlock;
using NUnit.Framework;

namespace Content.Tests.Shared._Mini;

[TestFixture]
public sealed class RoleUnlockCostTest
{
    private static readonly RoleUnlockPricingSettings Settings = new()
    {
        HoursPerCoinStep = 3,
        MinCost = 3,
        RegularCoinsPerStep = 2,
        CommandCoinsPerStep = 4,
    };

    [Test]
    public void ComputeCostDoesNotRoundToFive()
    {
        var tier = new RoleUnlockTierData { MaxCost = 100 };

        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(1), tier, Settings), Is.EqualTo(3));
        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(4), tier, Settings), Is.EqualTo(4));
        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(9), tier, Settings), Is.EqualTo(6));
        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(40), tier, Settings), Is.EqualTo(28));
    }

    [Test]
    public void ComputeCostHonoursCommandRateAndCap()
    {
        var commandTier = new RoleUnlockTierData { MaxCost = 50, Command = true };
        var cappedTier = new RoleUnlockTierData { MaxCost = 25 };

        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(40), commandTier, Settings), Is.EqualTo(50));
        Assert.That(RoleUnlockCostSystem.ComputeCost(TimeSpan.FromHours(40), cappedTier, Settings), Is.EqualTo(25));
    }
}
