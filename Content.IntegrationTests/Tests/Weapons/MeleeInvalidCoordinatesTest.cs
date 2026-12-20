// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared.CombatMode;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Timing;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Weapons;

/// <summary>
/// Reproduces the production error
/// "system.transform: Attempted to convert coordinates with invalid entity: EntId=0, X=-24,61, Y=-25,51".
/// A HeavyAttackEvent carried NetCoordinates for an entity that had already been deleted (the asteroid
/// grid was removed), so GetCoordinates resolved them to EntityUid.Invalid with the original local offset.
/// DoHeavyAttack falls back to the user's coordinates when the coordinates entity has no transform, but
/// the heavy-attack lunge afterwards still converted the raw attack coordinates and logged the error.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedMeleeWeaponSystem))]
public sealed class MeleeInvalidCoordinatesTest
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

        public void Clear()
        {
            lock (_messages)
                _messages.Clear();
        }

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }

    [Test]
    public async Task HeavyAttackWithStaleCoordinatesFallsBackWithoutLogging()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var melee = entMan.System<SharedMeleeWeaponSystem>();
        var combatMode = entMan.System<SharedCombatModeSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid user = default;
        EntityUid weapon = default;

        try
        {
            await server.WaitPost(() =>
            {
                user = entMan.SpawnEntity("MobHuman", map.GridCoords);
                weapon = entMan.SpawnEntity("BaseBallBat", map.GridCoords);
                combatMode.SetInCombatMode(user, true);
            });
            await server.WaitRunTicks(2);

            // Only errors from the attack itself matter; setup may have logged unrelated messages.
            errors.Clear();

            await server.WaitAssertion(() =>
            {
                var weaponComp = entMan.GetComponent<MeleeWeaponComponent>(weapon);
                weaponComp.NextAttack = TimeSpan.Zero;

                // The client's click referenced an entity that no longer exists on the server, so
                // GetCoordinates on the serialized NetCoordinates yields EntityUid.Invalid.
                var staleCoordinates = new EntityCoordinates(EntityUid.Invalid, new Vector2(-24.61f, -25.51f));
                var before = timing.CurTime;

                // Reaches the heavy-attack lunge in SharedMeleeWeaponSystem.AttemptAttack (line 611 in the
                // base revision), the same path OnHeavyAttack takes. An empty target list keeps the swing a miss.
                var attacked = melee.AttemptHeavyAttack(user, weapon, weaponComp, new List<EntityUid>(), staleCoordinates);

                var convertErrors = errors.Snapshot()
                    .Where(message => message.Contains("Attempted to convert coordinates"))
                    .ToArray();

                Assert.Multiple(() =>
                {
                    Assert.That(convertErrors, Is.Empty,
                        $"stale attack coordinates must not be converted: {string.Join('\n', convertErrors)}");
                    Assert.That(attacked, Is.True,
                        "the heavy attack must still be processed after falling back to the attacker's coordinates");
                    Assert.That(weaponComp.NextAttack, Is.GreaterThan(before),
                        "the attack cooldown must advance when the swing is processed");
                    Assert.That(weaponComp.Attacking, Is.True,
                        "the swing must reach the end of the attack attempt");
                });
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
