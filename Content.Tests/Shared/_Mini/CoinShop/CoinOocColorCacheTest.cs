// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;
using Content.Shared._Mini.CoinShop;
using NUnit.Framework;
using Robust.Shared.Network;

namespace Content.Tests.Shared._Mini.CoinShop;

[TestFixture]
public sealed class CoinOocColorCacheTest
{
    [Test]
    public void RemoveColorKeepsActiveSubscription()
    {
        var userId = new NetUserId(Guid.NewGuid());
        var expireDay = CoinOocColorCache.Today + 30;

        try
        {
            CoinOocColorCache.Set(userId, "#ff0000", expireDay);
            CoinOocColorCache.RemoveColor(userId);

            Assert.That(CoinOocColorCache.TryGet(userId, out _), Is.False);
            Assert.That(CoinOocColorCache.TryGetExpire(userId, out var actualExpireDay), Is.True);
            Assert.That(actualExpireDay, Is.EqualTo(expireDay));

            CoinOocColorCache.Set(userId, "#00ff00", expireDay);
            Assert.That(CoinOocColorCache.TryGet(userId, out var color), Is.True);
            Assert.That(color, Is.EqualTo("#00ff00"));
        }
        finally
        {
            CoinOocColorCache.Remove(userId);
        }
    }
}
