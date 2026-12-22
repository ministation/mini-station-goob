// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Server.Database;
using Content.Shared.CCVar;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Robust.Shared.Log;
using Robust.Shared.Timing;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Real SQLite checks for the atomic payroll wallet: starting balances, spend/overflow
/// refusals, per-round payout guard and concurrent calls.
/// </summary>
[TestFixture]
public sealed class PayrollDatabaseTest
{
    [Test]
    public async Task PayrollBalanceLifecycle()
    {
        var db = CreateInMemoryDb(out var connection);
        try
        {
            var player = Guid.NewGuid();

            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 4000, 0);
            AssertBalance(await db.ChangePayrollBalance(player, true, 0), 4000, 0);

            AssertBalance(await db.ChangePayrollBalance(player, false, -3940), 60, 0);
            AssertBalance(await db.ChangePayrollBalance(player, true, 5), 60, 5);
            Assert.That(await db.ChangePayrollBalance(player, false, -61), Is.Null);
            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 60, 5);

            AssertBalance(await db.ChangePayrollBalance(player, true, -5), 60, 0);
            AssertBalance(await db.ChangePayrollBalance(player, false, -60), 0, 0);
            // A spent-out wallet must stay initialized: the next read cannot grant the start again.
            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 0, 0);

            AssertBalance(await db.ChangePayrollBalance(player, false, 1), 1, 0);
            Assert.That(await db.ChangePayrollBalance(player, false, int.MaxValue), Is.Null);
            Assert.That(await db.ChangePayrollBalance(player, false, int.MinValue), Is.Null);
            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 1, 0);

            AssertBalance(await db.ChangePayrollBalance(player, true, int.MaxValue), 1, int.MaxValue);
            Assert.That(await db.ChangePayrollBalance(player, true, 1), Is.Null);
            Assert.That(await db.ChangePayrollBalance(player, true, int.MinValue), Is.Null);
            AssertBalance(await db.ChangePayrollBalance(player, true, -int.MaxValue), 1, 0);
        }
        finally
        {
            db.Shutdown();
            connection.Dispose();
        }
    }

    [Test]
    public async Task PayrollRoundPaysOncePerPlayer()
    {
        var db = CreateInMemoryDb(out var connection);
        try
        {
            var employee = Guid.NewGuid();
            AssertBalance(await db.ChangePayrollBalance(employee, false, 50, 10), 4050, 0);
            Assert.That(await db.ChangePayrollBalance(employee, false, 50, 10), Is.Null);
            Assert.That(await db.ChangePayrollBalance(employee, false, 50, 9), Is.Null);
            AssertBalance(await db.ChangePayrollBalance(employee, false, 0), 4050, 0);
            AssertBalance(await db.ChangePayrollBalance(employee, false, 50, 11), 4100, 0);
            Assert.That(await db.ChangePayrollBalance(employee, false, 50, 10), Is.Null);

            var taipan = Guid.NewGuid();
            AssertBalance(await db.ChangePayrollBalance(taipan, true, 2, 7), 4000, 2);
            Assert.That(await db.ChangePayrollBalance(taipan, true, 2, 7), Is.Null);
            Assert.That(await db.ChangePayrollBalance(taipan, true, 2, 6), Is.Null);
            AssertBalance(await db.ChangePayrollBalance(taipan, true, 2, 8), 4000, 4);
        }
        finally
        {
            db.Shutdown();
            connection.Dispose();
        }
    }

    [Test]
    public async Task PayrollRowsSurviveAntagTokenWrites()
    {
        var db = CreateInMemoryDb(out var connection);
        try
        {
            var player = Guid.NewGuid();
            await db.SetPlayerAntagTokenAmount(player, "balance", 7);
            await db.SetPlayerAntagTokenAmount(player, "monthly-earned", 3);
            AssertBalance(await db.ChangePayrollBalance(player, false, 25), 4025, 0);

            // AntagTokenSystem persists only its own keys and deletes rows it zeroes.
            await db.SetPlayerAntagTokenAmount(player, "balance", 9);
            await db.SetPlayerAntagTokenAmount(player, "monthly-earned", 0);
            await db.SetPlayerAntagTokenAmount(player, "monthly-year", 0);
            await db.SetPlayerAntagTokenAmount(player, "monthly-month", 0);
            await db.SetPlayerAntagTokenAmount(player, "last-donor-bonus-claim", 0);
            await db.SetPlayerAntagTokenAmount(player, "deposit-used-role-credit", 0);

            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 4025, 0);
            var tokens = await db.GetPlayerAntagTokens(player, default);
            Assert.That(tokens.Any(t => t.TokenId == "balance" && t.Amount == 9), Is.True);
            Assert.That(tokens.Any(t => t.TokenId == "monthly-earned"), Is.False);
        }
        finally
        {
            db.Shutdown();
            connection.Dispose();
        }
    }

    [Test]
    public async Task ConcurrentPayrollCallsAreAtomic()
    {
        var (db, path) = CreateFileDb();
        try
        {
            var player = Guid.NewGuid();
            var payouts = await Task.WhenAll(Enumerable.Range(0, 8)
                .Select(_ => db.ChangePayrollBalance(player, false, 25, 7)));
            Assert.That(payouts.Count(p => p != null), Is.EqualTo(1),
                "a payout in the same round must be applied once");
            AssertBalance(await db.ChangePayrollBalance(player, false, 0), 4025, 0);

            var spender = Guid.NewGuid();
            AssertBalance(await db.ChangePayrollBalance(spender, false, 0), 4000, 0);
            var spends = await Task.WhenAll(Enumerable.Range(0, 8)
                .Select(_ => db.ChangePayrollBalance(spender, false, -1330)));
            Assert.That(spends.Count(p => p != null), Is.EqualTo(3),
                "only three of eight 1330-credit spends fit into 4000");
            AssertBalance(await db.ChangePayrollBalance(spender, false, 0), 10, 0);
        }
        finally
        {
            db.Shutdown();
            SqliteConnection.ClearAllPools();
            TryDelete(path);
        }
    }

    [Test]
    public async Task PayrollWalletsAreIndependentPerPlayer()
    {
        var (db, path) = CreateFileDb();
        ServerDbSqlite reopened = null;
        try
        {
            var station = Guid.NewGuid();
            var taipan = Guid.NewGuid();
            var bystander = Guid.NewGuid();

            AssertBalance(await db.ChangePayrollBalance(station, false, 150), 4150, 0);
            AssertBalance(await db.ChangePayrollBalance(taipan, true, 3), 4000, 3);
            AssertBalance(await db.ChangePayrollBalance(bystander, false, 25), 4025, 0);

            // Operations on one player's wallet leave the other players' rows untouched.
            AssertBalance(await db.ChangePayrollBalance(station, false, -50), 4100, 0);
            AssertBalance(await db.ChangePayrollBalance(station, true, 0), 4100, 0);
            AssertBalance(await db.ChangePayrollBalance(taipan, false, 0), 4000, 3);
            AssertBalance(await db.ChangePayrollBalance(taipan, true, 0), 4000, 3);
            AssertBalance(await db.ChangePayrollBalance(bystander, false, 0), 4025, 0);

            db.Shutdown();
            SqliteConnection.ClearAllPools();

            // Wallets are stored per player id and survive opening the database again.
            reopened = CreateFileDb(path).Db;
            AssertBalance(await reopened.ChangePayrollBalance(station, false, 0), 4100, 0);
            AssertBalance(await reopened.ChangePayrollBalance(taipan, true, 0), 4000, 3);
            AssertBalance(await reopened.ChangePayrollBalance(bystander, false, 0), 4025, 0);
        }
        finally
        {
            db.Shutdown();
            reopened?.Shutdown();
            SqliteConnection.ClearAllPools();
            TryDelete(path);
        }
    }

    private static ServerDbSqlite CreateInMemoryDb(out SqliteConnection connection)
    {
        var logManager = new LogManager();
        var cfg = MockInterfaces.MakeConfigurationManager(
            new Mock<IGameTiming>().Object,
            logManager,
            loadCvarsFromTypes: [typeof(CCVars)]);
        cfg.SetCVar(CCVars.DatabaseSqliteDelay, 0);

        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        builder.UseSqlite(connection);
        var options = builder.Options;

        return new ServerDbSqlite(() => options, true, cfg, true, logManager.GetSawmill("db.ops"));
    }

    private static (ServerDbSqlite Db, string Path) CreateFileDb(string path = null)
    {
        var logManager = new LogManager();
        var cfg = MockInterfaces.MakeConfigurationManager(
            new Mock<IGameTiming>().Object,
            logManager,
            loadCvarsFromTypes: [typeof(CCVars)]);
        cfg.SetCVar(CCVars.DatabaseSqliteConcurrency, 3);
        cfg.SetCVar(CCVars.DatabaseSqliteDelay, 0);

        var dbPath = path ?? Path.Combine(Path.GetTempPath(), $"payroll-db-{Guid.NewGuid():N}.db");
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        builder.UseSqlite($"Data Source={dbPath}");
        var options = builder.Options;

        var db = new ServerDbSqlite(() => options, false, cfg, false, logManager.GetSawmill("db.ops"));
        return (db, dbPath);
    }

    private static void AssertBalance((int Credits, int Telecrystals)? actual, int credits, int telecrystals)
    {
        Assert.That(actual, Is.Not.Null);
        Assert.That(actual.Value.Credits, Is.EqualTo(credits));
        Assert.That(actual.Value.Telecrystals, Is.EqualTo(telecrystals));
    }

    private static void TryDelete(string path)
    {
        foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
        {
            try
            {
                var file = path + suffix;
                if (File.Exists(file))
                    File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }
}
