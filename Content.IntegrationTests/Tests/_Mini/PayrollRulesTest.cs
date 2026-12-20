// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Server._Mini.Payroll;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class PayrollRulesTest
{
    [Test]
    public void SalaryCalculationMatchesShiftRules()
    {
        // Regular crew: 120 credits/hour, no pay for under 10 active minutes, capped at 2 hours.
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(9.5), false, 100, 100), Is.Zero);
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(10), false, 100, 100), Is.EqualTo(20));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 100, 100), Is.EqualTo(120));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(180), false, 100, 100), Is.EqualTo(240));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 150, 100), Is.EqualTo(180));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 100, 75), Is.EqualTo(90));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 50, 50), Is.EqualTo(30));

        // Typan: 1 telecrystal per 30 active minutes, at most 2 per shift, regardless of money multipliers.
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(29), true, 100, 100), Is.Zero);
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(30), true, 100, 100), Is.EqualTo(1));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), true, 150, 50), Is.EqualTo(2));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(180), true, 100, 100), Is.EqualTo(2));
    }
}
