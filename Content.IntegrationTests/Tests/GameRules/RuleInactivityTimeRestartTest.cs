// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Shared.GameTicking;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.GameRules
{
    [TestFixture]
    [TestOf(typeof(InactivityTimeRestartRuleSystem))]
    [Category("GameRuleTests")]
    public sealed class RuleInactivityTimeRestartTest
    {
        [TestPrototypes]
        private const string Prototypes = @"
- type: gamePreset
  id: InactivityTestPreset
  name: extended-title
  description: extended-description
  showInVote: false
  rules:
  - InactivityTestRule

- type: entity
  id: InactivityTestRule
  parent: InactivityTimeRestart
  components:
  - type: InactivityRule
    inactivityMaxTime: 3
    roundEndDelay: 1

";

        [Test]
        public async Task DoesNotEndRoundWithPlayers()
        {
            await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
            var server = pair.Server;
            var ticker = server.System<GameTicker>();
            var timing = server.ResolveDependency<IGameTiming>();

            await server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                ticker.SetGamePreset("InactivityTestPreset");
                ticker.StartRound();
            });

            await pair.RunTicksSync(10);

            await server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ticker.IsGameRuleActive("InactivityTestRule"), Is.True,
                    "The inactivity rule from the preset is not active");
            });

            // The inactivity timer is 3 seconds. The connected client keeps the round
            // populated, so the rule must not end the round.
            await pair.RunTicksSync(timing.TickRate * 5);

            await server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound),
                    "Round ended while a player was still connected");
            });

            await pair.CleanReturnAsync();
        }
    }
}
