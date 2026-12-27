// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Server._Mini.Payroll;
using Content.Shared._Mini.Payroll;
using NUnit.Framework;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class PayrollRulesTest
{
    [Test]
    public void SalaryCalculationMatchesShiftRules()
    {
        // Regular crew: paid from their job rate, no pay for under 10 active minutes, capped at 2 hours.
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(9.5), false, 400, 100, 100), Is.Zero);
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(10), false, 400, 100, 100), Is.EqualTo(66));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 400, 100, 100), Is.EqualTo(400));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(180), false, 400, 100, 100), Is.EqualTo(800));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 400, 150, 100), Is.EqualTo(600));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 400, 100, 75), Is.EqualTo(300));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 400, 50, 50), Is.EqualTo(100));

        // Captain is the top of the salary scale.
        Assert.That(PayrollJobGrades.GetHourlyRate("Captain"), Is.EqualTo(PayrollJobGrades.CaptainHourlyRate));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), false, 1000, 100, 100), Is.EqualTo(1000));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(10), false, 1000, 100, 100), Is.EqualTo(166));

        // Typan: 10 telecrystals per hour, at most 20 per 2-hour shift, regardless of money multipliers.
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(5), true, 0, 100, 100), Is.Zero);
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(6), true, 0, 100, 100), Is.EqualTo(1));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(29), true, 0, 100, 100), Is.EqualTo(4));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(60), true, 0, 150, 50), Is.EqualTo(10));
        Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromMinutes(180), true, 0, 100, 100), Is.EqualTo(20));
    }

    [Test]
    public void JobGradesFollowRankAndDepartment()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PayrollJobGrades.GetHourlyRate("Captain"), Is.EqualTo(14000));
            Assert.That(PayrollJobGrades.GetHourlyRate("HeadOfSecurity"), Is.EqualTo(11500));
            Assert.That(PayrollJobGrades.GetHourlyRate("HeadOfPersonnel"), Is.EqualTo(11000));
            Assert.That(PayrollJobGrades.GetHourlyRate("Warden"), Is.EqualTo(9000));
            Assert.That(PayrollJobGrades.GetHourlyRate("MedicalDoctor"), Is.EqualTo(8000));
            Assert.That(PayrollJobGrades.GetHourlyRate("CargoTechnician"), Is.EqualTo(7500));
            Assert.That(PayrollJobGrades.GetHourlyRate("Clown"), Is.EqualTo(6500));
            Assert.That(PayrollJobGrades.GetHourlyRate("Passenger"), Is.Zero);
            Assert.That(PayrollJobGrades.GetHourlyRate("ChiefCentcom"), Is.EqualTo(25000));
            Assert.That(PayrollJobGrades.GetHourlyRate("CentralCommandAssistant"), Is.EqualTo(20000));
            Assert.That(PayrollJobGrades.GetHourlyRate("OperatorCentcom"), Is.EqualTo(23000));
            Assert.That(PayrollJobGrades.GetHourlyRate("TypanCommander"), Is.Zero);
            Assert.That(PayrollJobGrades.GetHourlyRate("UnlistedEventJob"), Is.EqualTo(PayrollJobGrades.DefaultHourlyRate));

            foreach (var job in new[]
                     {
                         "ChiefCentcom", "OperatorCentcom", "SpecialOfficer", "OfficerSpecialAssignments",
                         "BlueshieldOfficer", "NanotrasenRepresentative", "CentralCommandAssistant",
                         "MedicCentcom", "SecurityOfficerCentcom",
                     })
            {
                Assert.That(PayrollJobGrades.GetHourlyRate(job),
                    Is.InRange(PayrollJobGrades.CentralCommandMinHourlyRate,
                        PayrollJobGrades.CentralCommandMaxHourlyRate), job);
            }
        });
    }

    [Test]
    public void ExchangeRulesMatchRates()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PayrollExchange.CreditsPerCoin, Is.EqualTo(500));
            Assert.That(PayrollExchange.CoinsPerTelecrystal, Is.EqualTo(2));
            Assert.That(PayrollExchange.TryCreditsCost(500, out var coins), Is.True);
            Assert.That(coins, Is.EqualTo(1));
            Assert.That(PayrollExchange.TryCreditsCost(1000, out coins), Is.True);
            Assert.That(coins, Is.EqualTo(2));
            Assert.That(PayrollExchange.TryCreditsCost(750, out _), Is.False);
            Assert.That(PayrollExchange.TryCreditsCost(100, out _), Is.False);
            Assert.That(PayrollExchange.TryCreditsCost(0, out _), Is.False);
            Assert.That(PayrollExchange.TryCreditsCost(PayrollExchange.MaxCredits, out coins), Is.True);
            Assert.That(coins, Is.EqualTo(PayrollExchange.MaxCredits / PayrollExchange.CreditsPerCoin));
            Assert.That(PayrollExchange.TryCreditsCost(PayrollExchange.MaxCredits + PayrollExchange.CreditsPerCoin, out _), Is.False);

            Assert.That(PayrollExchange.TryTelecrystalsCost(1, out coins), Is.True);
            Assert.That(coins, Is.EqualTo(2));
            Assert.That(PayrollExchange.TryTelecrystalsCost(PayrollExchange.MaxTelecrystals, out coins), Is.True);
            Assert.That(coins, Is.EqualTo(PayrollExchange.MaxTelecrystals * 2));
            Assert.That(PayrollExchange.TryTelecrystalsCost(0, out _), Is.False);
            Assert.That(PayrollExchange.TryTelecrystalsCost(PayrollExchange.MaxTelecrystals + 1, out _), Is.False);
        });
    }

    [Test]
    public void BankActionsMatchJobSide()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PayrollExchange.IsTypanJob("TypanCommander"), Is.True);
            Assert.That(PayrollExchange.IsTypanJob("TypanTechnician"), Is.True);
            Assert.That(PayrollExchange.IsTypanJob("CargoTechnician"), Is.False);
            Assert.That(PayrollExchange.IsTypanJob("OperatorCentcom"), Is.False);
            Assert.That(PayrollExchange.IsTypanJob(""), Is.False);

            // Station roles use only the credit bank.
            Assert.That(PayrollExchange.IsBankActionAllowed(false, PayrollAction.WithdrawCredits), Is.True);
            Assert.That(PayrollExchange.IsBankActionAllowed(false, PayrollAction.DepositCredits), Is.True);
            Assert.That(PayrollExchange.IsBankActionAllowed(false, PayrollAction.DepositTelecrystals), Is.False);
            Assert.That(PayrollExchange.IsBankActionAllowed(false, PayrollAction.WithdrawTelecrystals), Is.False);
            Assert.That(PayrollExchange.IsBankActionAllowed(false, PayrollAction.BankExchangeTelecrystals), Is.False);

            // Taipan roles use only the telecrystal bank.
            Assert.That(PayrollExchange.IsBankActionAllowed(true, PayrollAction.WithdrawCredits), Is.False);
            Assert.That(PayrollExchange.IsBankActionAllowed(true, PayrollAction.DepositCredits), Is.False);
            Assert.That(PayrollExchange.IsBankActionAllowed(true, PayrollAction.DepositTelecrystals), Is.True);
            Assert.That(PayrollExchange.IsBankActionAllowed(true, PayrollAction.WithdrawTelecrystals), Is.True);
            Assert.That(PayrollExchange.IsBankActionAllowed(true, PayrollAction.BankExchangeTelecrystals), Is.True);

            // Opening views and non-bank actions are not tied to the bank side.
            foreach (var action in new[]
                     {
                         PayrollAction.Shop, PayrollAction.Bank, PayrollAction.Management,
                         PayrollAction.ExchangeCredits, PayrollAction.ExchangeTelecrystals,
                         PayrollAction.SetRate, PayrollAction.SetShiftRate, PayrollAction.Dismiss,
                     })
            {
                Assert.That(PayrollExchange.IsBankActionAllowed(false, action), Is.True, $"station {action}");
                Assert.That(PayrollExchange.IsBankActionAllowed(true, action), Is.True, $"taipan {action}");
            }
        });
    }

    [Test]
    public void WithdrawLimitsStayWithinBankRules()
    {
        Assert.Multiple(() =>
        {
            Assert.That(PayrollExchange.MaxCreditsWithdraw, Is.EqualTo(1000));
            Assert.That(PayrollExchange.MaxTelecrystalsPerShift, Is.EqualTo(20));
            Assert.That(PayrollExchange.MaxCreditsWithdraw, Is.InRange(1, PayrollExchange.MaxCredits));
            Assert.That(PayrollExchange.MaxTelecrystalsPerShift, Is.InRange(1, PayrollExchange.MaxTelecrystals));

            // Pay multipliers cannot turn a passenger into a salaried employee.
            Assert.That(PayrollSystem.CalculateSalary(TimeSpan.FromHours(2), false,
                PayrollJobGrades.GetHourlyRate("Passenger"), 150, 100), Is.Zero);
            Assert.That(PayrollJobGrades.GetHourlyRate("CargoTechnician"), Is.EqualTo(7500));
            Assert.That(PayrollJobGrades.GetHourlyRate("Passenger"), Is.Zero);
            foreach (var job in new[] { "TypanCommander", "TypanTechnician" })
            {
                Assert.That(PayrollExchange.IsTypanJob(job), Is.True, job);
                Assert.That(PayrollJobGrades.GetHourlyRate(job), Is.Zero, job);
            }

            // The bank state contract carries the job icon and base rate for management windows.
            var employee = new PayrollEmployee(7, "Alexandra Longsurname", "CargoTechnician", 125, false,
                "JobIconCargoTechnician", 7500);
            Assert.That(employee.JobIcon, Is.EqualTo("JobIconCargoTechnician"));
            Assert.That(employee.HourlyRate, Is.EqualTo(7500));
        });
    }
}
