// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Server.ServerUpdates;
using NUnit.Framework;

namespace Content.Tests.Server.ServerUpdates;

[TestFixture, TestOf(typeof(ServerUpdateManager))]
[Parallelizable(ParallelScope.All)]
public sealed class ServerUpdateManagerTest
{
    [Test]
    [TestCase(4, 5, ExpectedResult = false)]
    [TestCase(5, 5, ExpectedResult = true)]
    [TestCase(6, 5, ExpectedResult = false)]
    [TestCase(23, 5, ExpectedResult = false)]
    [TestCase(23, -1, ExpectedResult = true)]
    public bool UpdateRestartWaitsForWindow(int hour, int windowHour)
    {
        return ServerUpdateManager.InUpdateWindow(new DateTime(2026, 12, 8, hour, 30, 0), windowHour);
    }

    [Test]
    [TestCase(5, 54, 5, ExpectedResult = false)]
    [TestCase(5, 55, 5, ExpectedResult = true)]
    [TestCase(5, 59, 5, ExpectedResult = true)]
    [TestCase(6, 0, 5, ExpectedResult = false)]
    [TestCase(5, 55, -1, ExpectedResult = false)]
    public bool WindowEndAppliesPendingUpdate(int hour, int minute, int windowHour)
    {
        return ServerUpdateManager.AtUpdateWindowEnd(new DateTime(2026, 12, 8, hour, minute, 0), windowHour);
    }
}
