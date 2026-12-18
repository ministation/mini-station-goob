// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Shared.Clumsy;
using Content.Shared.Weapons.Ranged;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Clumsy;

[TestFixture]
[TestOf(typeof(ClumsySystem))]
public sealed class ClumsyGunMessageTest
{
    private sealed class ErrorLogCapture : ILogHandler
    {
        private readonly List<string> _messages = new();

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (_messages)
                _messages.Add(message.RenderMessage());
        }

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }

    /// <summary>
    /// The gun failure message takes the gun as a Fluent argument. Passing no arguments made
    /// localization fail with ArgumentOutOfRangeException(Parameter 'arg') in the server log.
    /// </summary>
    [Test]
    public async Task FailingGunShotFormatsGunArgument()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errorLogs = new ErrorLogCapture();
        var locSawmill = logMan.GetSawmill("loc");
        locSawmill.AddHandler(errorLogs);
        try
        {
            await server.WaitAssertion(() =>
            {
                var shooter = entMan.SpawnEntity("MobHuman", map.GridCoords);
                var gunUid = entMan.SpawnEntity("WeaponPistolMk58", map.GridCoords);
                var gun = entMan.GetComponent<GunComponent>(gunUid);

                var clumsy = entMan.EnsureComponent<ClumsyComponent>(shooter);
                clumsy.ClumsyDefaultCheck = 1f;
                clumsy.GunShootFailDamage = null;

                var ev = new SelfBeforeGunShotEvent(
                    shooter,
                    (gunUid, gun),
                    new List<(EntityUid?, IShootable)>());
                entMan.EventBus.RaiseLocalEvent(shooter, ev);

                Assert.That(ev.Cancelled, Is.True, "a clumsy shooter must fail the shot");
                Assert.That(errorLogs.Snapshot().Where(message => message.Contains("clumsy-gun-fail-message")),
                    Is.Empty, "the gun failure message must be formatted with the gun argument");
            });
        }
        finally
        {
            locSawmill.RemoveHandler(errorLogs);
        }

        await pair.CleanReturnAsync();
    }
}
