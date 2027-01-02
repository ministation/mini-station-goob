// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Server._Mini.NeuroPlayer;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests.Server._Mini.NeuroPlayer;

/// <summary>
/// Мини: механические ограничения варнов ИИ-администратора: срок действия и запрет варна
/// на автора тикета без логов по цели.
/// </summary>
[TestFixture]
public sealed class NeuroWarnPolicyTest
{
    private static readonly NetUserId Author = new NetUserId(Guid.NewGuid());
    private static readonly NetUserId Other = new NetUserId(Guid.NewGuid());

    [Test]
    public void ExpiryUsesConfiguredDays()
    {
        var now = new DateTime(2026, 12, 21, 16, 43, 0, DateTimeKind.Utc);
        Assert.That(NeuroWarnPolicy.GetExpiry(now, 30), Is.EqualTo(now.AddDays(30)));
        Assert.That(NeuroWarnPolicy.GetExpiry(now, 1), Is.EqualTo(now.AddDays(1)));
    }

    [Test]
    [TestCase(0)]
    [TestCase(-1)]
    public void ZeroOrNegativeExpiryMeansPermanent(int days)
    {
        Assert.That(NeuroWarnPolicy.GetExpiry(DateTime.UtcNow, days), Is.Null);
    }

    [Test]
    public void RejectsWarnOnTicketAuthor()
    {
        Assert.That(NeuroWarnPolicy.CheckTarget(Author, Author, hasEvidence: true), Is.Not.Null);
    }

    [Test]
    public void RejectsWarnWithoutEvidence()
    {
        Assert.That(NeuroWarnPolicy.CheckTarget(Author, Other, hasEvidence: false), Is.Not.Null);
    }

    [Test]
    public void AllowsWarnOnAnotherPlayerWithEvidence()
    {
        Assert.That(NeuroWarnPolicy.CheckTarget(Author, Other, hasEvidence: true), Is.Null);
    }
}
