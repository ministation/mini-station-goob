// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.GameTicking.Managers;
using Content.Client.Ghost;
using Content.Client.Lobby;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.IntegrationTests.Pair;
using Content.Server.GameTicking;
using Content.Server.Mind;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Players;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Ghost;

[TestFixture]
public sealed class GhostReturnToRoundTest
{
    private const string TestMobProtoId = "GhostRespawnTestMob";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          id: {TestMobProtoId}
          components:
          - type: MindContainer
          - type: MobState
        """;

    [Test]
    public async Task RespawnOnlyAfterDelay()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            Dirty = true,
            DummyTicker = false,
        });

        var server = pair.Server;
        var client = pair.Client;
        var sEntMan = server.ResolveDependency<IEntityManager>();
        var sPlayerMan = server.ResolveDependency<IPlayerManager>();
        var sTicker = sEntMan.System<GameTicker>();
        var sMind = sEntMan.System<MindSystem>();
        var sTiming = server.ResolveDependency<IGameTiming>();
        var sGhost = sEntMan.System<SharedGhostSystem>();
        var cGhost = client.System<GhostSystem>();
        var cTicker = client.System<ClientGameTicker>();
        var cState = client.ResolveDependency<IStateManager>();
        var cUi = client.ResolveDependency<IUserInterfaceManager>();
        var cLoc = client.ResolveDependency<ILocalizationManager>();
        var cConsole = client.ResolveDependency<IConsoleHost>();

        Assert.That(client.Session, Is.Not.Null);
        var session = sPlayerMan.GetSessionById(client.Session!.UserId);

        var mapData = await pair.CreateTestMap();
        var coords = new MapCoordinates(new Vector2(0.5f, 0.5f), mapData.MapId);

        // Same as production: respawn returns the ghost to the lobby, where they can latejoin again.
        await server.WaitAssertion(() => server.CfgMan.SetCVar(CCVars.GameLobbyEnabled, true));

        EntityUid mob = default;
        EntityUid mindId = default;
        await server.WaitPost(() =>
        {
            mob = sEntMan.SpawnEntity(TestMobProtoId, coords);
            var mind = sMind.CreateMind(session.UserId, "GhostRespawnTest");
            mindId = mind.Owner;
            sMind.TransferTo(mind, mob, mind: mind.Comp);
        });
        await pair.RunTicksSync(10);

        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(mob));
            Assert.That(sEntMan.HasComponent<GhostComponent>(mob), Is.False);
        });

        // A non-ghost must not be able to trigger the respawn request.
        await client.WaitPost(() => cGhost.ReturnToRound());
        await pair.RunTicksSync(10);
        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(mob), "A non-ghost respawn request must be ignored.");
            Assert.That(sEntMan.TryGetComponent<MindComponent>(mindId, out var mind) && mind.UserId == session.UserId);
        });

        cConsole.ExecuteCommand("ghost");
        await pair.RunTicksSync(10);

        var ghost = session.AttachedEntity!.Value;
        Assert.Multiple(() =>
        {
            Assert.That(sEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(ghost, Is.Not.EqualTo(mob));
        });

        var readyText = cLoc.GetString("ghost-gui-return-to-round-button");
        await client.WaitAssertion(() =>
        {
            var gui = cUi.GetActiveUIWidgetOrNull<GhostGui>();
            Assert.That(gui, Is.Not.Null, "Ghost HUD is not loaded.");
            var button = gui!.FindControl<Button>("ReturnToRoundButton");
            Assert.That(button, Is.Not.Null, "Ghost HUD has no respawn button.");
            Assert.Multiple(() =>
            {
                Assert.That(button!.Visible, Is.True);
                Assert.That(button.Disabled, Is.True, "Respawn must be locked during the first 10 minutes.");
                Assert.That(button.Text, Does.StartWith(readyText));
                Assert.That(button.Text, Is.Not.EqualTo(readyText), "Respawn button must show a countdown.");
            });
        });

        // A request before the delay elapses does nothing.
        await client.WaitPost(() => cGhost.ReturnToRound());
        await pair.RunTicksSync(10);
        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.EqualTo(ghost), "Respawn happened before the delay elapsed.");
            Assert.That(sEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(sTicker.UserHasJoinedGame(session), Is.True);
        });

        // Move the moment of death 11 minutes into the past.
        await server.WaitPost(() =>
        {
            var ghostComp = sEntMan.GetComponent<GhostComponent>(ghost);
            sGhost.SetTimeOfDeath((ghost, ghostComp), sTiming.RealTime - TimeSpan.FromMinutes(11));
        });
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            var gui = cUi.GetActiveUIWidgetOrNull<GhostGui>();
            var button = gui?.FindControl<Button>("ReturnToRoundButton");
            Assert.That(button, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(button!.Disabled, Is.False, "Respawn must unlock after 10 minutes.");
                Assert.That(button.Text, Is.EqualTo(readyText));
            });
        });

        await client.WaitPost(() => cGhost.ReturnToRound());
        await pair.RunTicksSync(15);

        Assert.Multiple(() =>
        {
            Assert.That(session.AttachedEntity, Is.Null, "Player was not returned to the lobby.");
            Assert.That(sTicker.UserHasJoinedGame(session), Is.False);
            Assert.That(sTicker.PlayerGameStatuses[session.UserId], Is.EqualTo(PlayerGameStatus.NotReadyToPlay));
            Assert.That(sEntMan.Deleted(ghost), Is.True, "Ghost was not deleted after respawn.");
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(cState.CurrentState, Is.TypeOf<LobbyState>(), "Client did not return to the lobby state.");
            Assert.That(cTicker.IsGameStarted, Is.True, "Round is not running, so late join would be unavailable.");
        });

        await pair.CleanReturnAsync();
    }
}
