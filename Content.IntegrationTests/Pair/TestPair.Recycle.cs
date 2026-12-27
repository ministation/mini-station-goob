// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Preferences;
using NUnit.Framework;
using Robust.Shared.Player;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Pair;

// This partial class contains logic related to recycling & disposing test pairs.
public sealed partial class TestPair
{
    protected override async Task Cleanup()
    {
        await base.Cleanup();
        await ResetModifiedPreferences();
    }

    private async Task ResetModifiedPreferences()
    {
        var prefMan = Server.ResolveDependency<IServerPreferencesManager>();
        foreach (var user in _modifiedProfiles)
        {
            await Server.WaitPost(() => prefMan.SetProfile(user, 0, new HumanoidCharacterProfile()).Wait());
        }

        _modifiedProfiles.Clear();
    }

    protected override async Task Recycle(PairSettings next, TextWriter testOut)
    {
        // Move to pre-round lobby. Required to toggle dummy ticker on and off
        var gameTicker = Server.System<GameTicker>();
        if (gameTicker.RunLevel != GameRunLevel.PreRoundLobby)
        {
            await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Restarting round.");
            Server.CfgMan.SetCVar(CCVars.GameDummyTicker, false);
            Assert.That(gameTicker.DummyTicker, Is.False);
            Server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true);
            await Server.WaitPost(() => gameTicker.RestartRound());
            await PoolManager.WaitUntil(Server,
                () => gameTicker.RunLevel == GameRunLevel.PreRoundLobby || gameTicker.MapsReady,
                maxTicks: 1200);
            await RunTicksSync(1);
        }

        //Apply Cvars
        await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Setting CVar ");
        await ApplySettings(next);
        await RunTicksSync(1);

        // A previous test may have left a custom game preset behind (e.g. a test-only preset whose rules
        // require players). Starting a round with it is cancelled by the min-player rule check when no one
        // is ready: the ticker restarts the round and delays the next start by 30 s, so the pair never
        // reaches InRound and the next test times out. Freshly created pairs have no preset selected yet
        // (they are born with the dummy ticker on), so restore exactly that state.
        await Server.WaitPost(() => gameTicker.SetGamePreset((GamePresetPrototype?) null));

        // Restart server.
        await testOut.WriteLineAsync($"Recycling: {Watch.Elapsed.TotalMilliseconds} ms: Restarting server again");
        await Server.WaitPost(() => Server.EntMan.FlushEntities());
        await Server.WaitPost(() => gameTicker.RestartRound());
        var poolNext = (PoolSettings) next;
        if (!poolNext.DummyTicker && !poolNext.InLobby)
        {
            await PoolManager.WaitUntil(Server,
                () => gameTicker.MapsReady && gameTicker.RunLevel == GameRunLevel.InRound,
                maxTicks: 1200);
        }
        else
        {
            await RunTicksSync(1);
        }
    }

    public override void ValidateSettings(PairSettings s)
    {
        base.ValidateSettings(s);
        var settings = (PoolSettings) s;

        var cfg = Server.CfgMan;
        Assert.That(cfg.GetCVar(CCVars.AdminLogsEnabled), Is.EqualTo(settings.AdminLogsEnabled));
        Assert.That(cfg.GetCVar(CCVars.GameLobbyEnabled), Is.EqualTo(settings.InLobby));
        Assert.That(cfg.GetCVar(CCVars.GameDummyTicker), Is.EqualTo(settings.DummyTicker));

        var ticker = Server.System<GameTicker>();
        Assert.That(ticker.DummyTicker, Is.EqualTo(settings.DummyTicker));

        var expectPreRound = settings.InLobby | settings.DummyTicker;
        var expectedLevel = expectPreRound ? GameRunLevel.PreRoundLobby : GameRunLevel.InRound;
        Assert.That(ticker.RunLevel, Is.EqualTo(expectedLevel));

        if (ticker.DummyTicker || !settings.Connected)
            return;

        var sPlayer = Server.ResolveDependency<ISharedPlayerManager>();
        var session = sPlayer.Sessions.Single();
        Assert.That(ticker.PlayerGameStatuses.TryGetValue(session.UserId, out var status), Is.True,
            "Connected player missing from GameTicker.PlayerGameStatuses after pair setup.");
        var expected = settings.InLobby
            ? PlayerGameStatus.NotReadyToPlay
            : PlayerGameStatus.JoinedGame;

        Assert.That(status, Is.EqualTo(expected));

        if (settings.InLobby)
        {
            Assert.That(session.AttachedEntity, Is.Null);
            return;
        }

        Assert.That(session.AttachedEntity, Is.Not.Null);
        Assert.That(Server.EntMan.EntityExists(session.AttachedEntity));
        Assert.That(Server.EntMan.HasComponent<MindContainerComponent>(session.AttachedEntity));
        var mindCont = Server.EntMan.GetComponent<MindContainerComponent>(session.AttachedEntity!.Value);
        Assert.That(mindCont.Mind, Is.Not.Null);
        Assert.That(Server.EntMan.TryGetComponent(mindCont.Mind, out MindComponent? mind));
        Assert.That(mind!.VisitingEntity, Is.Null);
        Assert.That(mind.OwnedEntity, Is.EqualTo(session.AttachedEntity!.Value));
        Assert.That(mind.UserId, Is.EqualTo(session.UserId));
    }

    // CleanReturnAsync returns the pair to the pool while the test's `await using` scope is still open.
    // If the next test already acquired the pair, the previous owner's late DisposeAsync must not
    // dirty-dispose it: ActivateContext reassigns TestOut to the new test's writer.
    public new ValueTask DisposeAsync()
    {
        if ((State is PairState.InUse or PairState.CleanDisposed) &&
            !ReferenceEquals(TestOut, TestContext.Out))
        {
            return ValueTask.CompletedTask;
        }

        return base.DisposeAsync();
    }
}