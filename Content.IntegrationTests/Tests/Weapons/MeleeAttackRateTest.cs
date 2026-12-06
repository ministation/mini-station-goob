// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared.CombatMode;
using Content.Shared._Lavaland.Weapons.Melee.Components;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Weapons;

/// <summary>
/// Regression for the server freeze of 05.12: a melee weapon with a non-positive, NaN or infinite
/// attack rate put <see cref="SharedMeleeWeaponSystem"/> into an endless cooldown loop.
/// The loop increments <see cref="MeleeWeaponComponent.NextAttack"/> by one attack interval, so an
/// interval that is zero or negative never makes it greater than the current time.
/// </summary>
[TestFixture]
public sealed class MeleeAttackRateTest
{
    /// <summary>
    /// Attack rate modifiers that used to hang or crash the cooldown loop.
    /// </summary>
    private static readonly (float? Flat, float? Multiplier, string Name)[] BrokenRates =
    {
        (-100f, null, "negative rate"),
        (-1f, null, "zero rate"),
        (null, 0f, "zero multiplier"),
        (null, 1e30f, "interval rounds to zero ticks"),
        (null, float.PositiveInfinity, "infinite rate"),
        (null, float.NaN, "NaN rate"),
    };

    [Test]
    public async Task BrokenAttackRateStillAdvancesCooldown()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var melee = entMan.System<SharedMeleeWeaponSystem>();
        var combatMode = entMan.System<SharedCombatModeSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        var map = await pair.CreateTestMap();

        EntityUid user = default;
        EntityUid weapon = default;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            weapon = entMan.SpawnEntity("BaseBallBat", map.GridCoords);
            combatMode.SetInCombatMode(user, true);
        });
        await server.WaitRunTicks(2);

        foreach (var (flat, multiplier, name) in BrokenRates)
        {
            await server.WaitPost(() =>
            {
                var target = entMan.SpawnEntity("MobCow", map.GridCoords.Offset(new Vector2(1f, 0f)));
                var weaponComp = entMan.GetComponent<MeleeWeaponComponent>(weapon);
                weaponComp.NextAttack = TimeSpan.Zero;

                var speed = entMan.EnsureComponent<WeaponUpgradeSpeedComponent>(weapon);
                speed.BonusAttackRate = flat;
                speed.AttackRateMultiplier = multiplier;

                var before = timing.CurTime;
                melee.AttemptLightAttack(user, weapon, weaponComp, target);

                Assert.That(weaponComp.NextAttack, Is.GreaterThan(before),
                    $"the cooldown must advance instead of spinning on a {name}");
            });
        }

        await pair.CleanReturnAsync();
    }
}
