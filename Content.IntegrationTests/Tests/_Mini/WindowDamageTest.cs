// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class WindowDamageTest
{
    private static readonly DamageSpecifier PistolShot = new() { DamageDict = { { "Piercing", 16f } } };
    private static readonly DamageSpecifier ShotgunPellet = new()
    {
        DamageDict = { { "Piercing", 10f }, { "Structural", 15f } },
    };
    private static readonly DamageSpecifier MeleeHit = new() { DamageDict = { { "Blunt", 10f } } };

    [Test]
    public async Task WindowsBreakFromGunfireShotgunsAndMelee()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var damageable = server.System<DamageableSystem>();

        await server.WaitAssertion(() =>
        {
            var normal = Measure(entMan, damageable, map.GridCoords, "Window");
            var reinforced = Measure(entMan, damageable, map.GridCoords, "ReinforcedWindow");
            var shuttle = Measure(entMan, damageable, map.GridCoords, "ShuttleWindow");

            Assert.Multiple(() =>
            {
                Assert.That(normal.Pistol, Is.InRange(1, 10), "regular window must stay fragile");
                Assert.That(normal.Shotgun, Is.InRange(1, 2), "regular window must stay fragile");
                Assert.That(normal.Melee, Is.InRange(1, 10), "regular window must stay fragile");

                Assert.That(reinforced.Pistol, Is.InRange(5, 12), "reinforced window must break from pistol fire");
                Assert.That(reinforced.Shotgun, Is.InRange(1, 3), "reinforced window must break from a shotgun");
                Assert.That(reinforced.Melee, Is.InRange(10, 20), "reinforced window must break from melee");

                Assert.That(shuttle.Pistol, Is.InRange(10, 20), "shuttle window must break from pistol fire");
                Assert.That(shuttle.Shotgun, Is.InRange(1, 3), "shuttle window must break from a shotgun");
                Assert.That(shuttle.Melee, Is.InRange(10, 20), "shuttle window must break from melee");

                Assert.That(reinforced.Pistol, Is.GreaterThan(normal.Pistol), "reinforced must be tougher than regular");
                Assert.That(shuttle.Pistol, Is.GreaterThan(reinforced.Pistol), "shuttle must be tougher than reinforced");
                Assert.That(reinforced.Melee, Is.GreaterThan(normal.Melee), "reinforced must be tougher than regular");
                Assert.That(shuttle.Melee, Is.GreaterThan(reinforced.Melee), "shuttle must be tougher than reinforced");
                Assert.That(shuttle.Shotgun, Is.GreaterThanOrEqualTo(reinforced.Shotgun), "shuttle must not be weaker than reinforced");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static (int Pistol, int Shotgun, int Melee) Measure(
        IEntityManager entMan,
        DamageableSystem damageable,
        EntityCoordinates coords,
        string proto)
    {
        return (
            AttacksToBreak(entMan, damageable, coords, proto, PistolShot, maxAttacks: 50),
            AttacksToBreak(entMan, damageable, coords, proto, ShotgunPellet, hitsPerAttack: 6, maxAttacks: 10),
            AttacksToBreak(entMan, damageable, coords, proto, MeleeHit, maxAttacks: 50));
    }

    private static int AttacksToBreak(
        IEntityManager entMan,
        DamageableSystem damageable,
        EntityCoordinates coords,
        string proto,
        DamageSpecifier damage,
        int hitsPerAttack = 1,
        int maxAttacks = 100)
    {
        var target = entMan.SpawnEntity(proto, coords);
        var attacks = 0;
        while (!entMan.IsQueuedForDeletion(target))
        {
            for (var i = 0; i < hitsPerAttack && !entMan.IsQueuedForDeletion(target); i++)
            {
                Assert.That(damageable.TryChangeDamage(target, damage), Is.True,
                    $"{proto} must take damage from {damage}");
            }

            attacks++;
            Assert.That(attacks, Is.LessThanOrEqualTo(maxAttacks),
                $"{proto} must break in a reasonable number of hits");
        }

        return attacks;
    }
}
