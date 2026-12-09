// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Chat;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Chat;

[TestFixture]
public sealed class AutoEmotePauseTest
{
    [Test]
    public async Task DeletingPausedEmptyAutoEmoteDoesNotOverflow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSys = server.System<SharedMapSystem>();

        EntityUid uid = default;

        await server.WaitPost(() =>
        {
            uid = entMan.SpawnEntity(null, map.GridCoords);
            var autoEmote = entMan.EnsureComponent<AutoEmoteComponent>(uid);
            Assert.That(autoEmote.NextEmoteTime, Is.EqualTo(TimeSpan.MaxValue));
        });

        await server.WaitRunTicks(1);
        await server.WaitPost(() => mapSys.SetPaused(map.MapId, true));
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.IsPaused(uid), Is.True);
            Assert.DoesNotThrow(() => entMan.DeleteEntity(uid));
        });

        await pair.CleanReturnAsync();
    }
}
