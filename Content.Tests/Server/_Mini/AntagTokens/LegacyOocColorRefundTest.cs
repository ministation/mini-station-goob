// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using Content.Server._Mini.AntagTokens;
using Content.Server.Database;
using NUnit.Framework;

namespace Content.Tests.Server._Mini.AntagTokens;

/// <summary>
/// One-off migration for the removed coin OOC nick color: the player gets back the paid value of the unused days.
/// </summary>
[TestFixture]
[Parallelizable(ParallelScope.All)]
public sealed class LegacyOocColorRefundTest
{
    private static PlayerAntagToken Token(string id, int amount) =>
        new() { TokenId = id, Amount = amount };

    [Test]
    public void NoLegacyRowsRefundsNothing()
    {
        var tokens = new List<PlayerAntagToken> { Token("balance", 100) };
        Assert.That(AntagTokenSystem.GetLegacyOocColorRefund(tokens, 300), Is.Zero);
    }

    [Test]
    public void ActiveSubscriptionRefundsRemainingDays()
    {
        var tokens = new List<PlayerAntagToken>
        {
            Token("balance", 100),
            Token("ooc-color:CoinOocMint", 1),
            Token("ooc-color:CoinOocMint:selected", 1),
            Token("ooc-color-expire", 312),
        };

        Assert.That(AntagTokenSystem.GetLegacyOocColorRefund(tokens, 300), Is.EqualTo(16));
    }

    [Test]
    public void ExpiredSubscriptionRefundsNothing()
    {
        var tokens = new List<PlayerAntagToken>
        {
            Token("ooc-color:CoinOocMint", 0),
            Token("ooc-color-expire", 299),
        };

        Assert.That(AntagTokenSystem.GetLegacyOocColorRefund(tokens, 300), Is.Zero);
    }

    [Test]
    public void DisableOnlyRowKeepsNoRefund()
    {
        var tokens = new List<PlayerAntagToken>
        {
            Token("ooc-color:CoinOocMint", 1),
            Token("ooc-color:CoinOocMint:selected", 0),
        };

        Assert.That(AntagTokenSystem.GetLegacyOocColorRefund(tokens, 300), Is.Zero);
    }
}
