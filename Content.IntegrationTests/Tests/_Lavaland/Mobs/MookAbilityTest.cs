// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Common.Gibbing;
using Content.Server._Lavaland.Mobs;
using Content.Server._Lavaland.Ruins;
using Content.Shared._Lavaland.Mobs;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Throwing;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Lavaland.Mobs;

/// <summary>
/// TG mook abilities: a provoked mook winds up for a leap at its attacker,
/// and a village mook that strays too far jumps back home.
/// </summary>
[TestFixture]
public sealed class MookAbilityTest
{
    [Test]
    public async Task ProvokedMookStartsLeapWindup()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSys = server.System<SharedMapSystem>();
        var damageable = server.System<DamageableSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        EntityUid mook = default;
        EntityUid human = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var map);
            var coords = new MapCoordinates(0, 0, map);
            mook = entMan.SpawnEntity("MobLavalandMookWorker", coords);
            human = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(3, 0)));
        });

        await server.WaitRunTicks(2);

        // An unprovoked mook never leaps.
        await server.WaitRunTicks(60);
        await server.WaitPost(() =>
        {
            Assert.That(
                appearance.TryGetData(mook, MookVisuals.Leaping, out bool leaping) && leaping,
                Is.False, "an unprovoked mook must not leap");
        });

        // Hit the mook: retaliation + the TG leap wind-up.
        await server.WaitPost(() =>
        {
            var hit = new DamageSpecifier();
            hit.DamageDict["Blunt"] = 5;
            damageable.TryChangeDamage(mook, hit, origin: human);
        });

        await server.WaitRunTicks(30);

        await server.WaitPost(() =>
        {
            Assert.That(
                appearance.TryGetData(mook, MookVisuals.Leaping, out bool leaping) && leaping,
                Is.True, "a provoked mook should wind up its leap");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StrayedVillageMookJumpsHome()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSys = server.System<SharedMapSystem>();
        var xformSys = server.System<SharedTransformSystem>();

        EntityUid mook = default;
        MapCoordinates village = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var map);
            village = new MapCoordinates(0, 0, map);

            // A bare village marker: the component without the village builder.
            var marker = entMan.SpawnEntity(null, village);
            entMan.AddComponent<MookVillageSpawnerComponent>(marker);

            mook = entMan.SpawnEntity("MobLavalandMookWorker", new MapCoordinates(30, 0, map));
        });

        await server.WaitRunTicks(240);

        var distance = 0f;
        await server.WaitPost(() =>
        {
            var mookPos = xformSys.GetMapCoordinates(mook);
            distance = (mookPos.Position - village.Position).Length();
        });

        Assert.That(distance, Is.LessThan(10f), "a mook far from its village should jump back home");

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeadMookDoesNotLeapOrFinishCombo()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapSys = server.System<SharedMapSystem>();
        var mobState = entMan.System<MobStateSystem>();
        var damageable = entMan.System<DamageableSystem>();
        var timing = server.ResolveDependency<IGameTiming>();

        EntityUid mook = default;
        MapCoordinates mookStart = default;

        await server.WaitPost(() =>
        {
            mapSys.CreateMap(out var map);
            mookStart = new MapCoordinates(0, 0, map);
            mook = entMan.SpawnEntity("MobLavalandMookWorker", mookStart);
            var leapTarget = entMan.SpawnEntity("TargetHuman", mookStart.Offset(new Vector2(5, 0)));
            entMan.EnsureComponent<DamageGibImmuneComponent>(mook);

            var leap = entMan.GetComponent<MookLeapComponent>(mook);
            leap.LeapTarget = leapTarget;
            leap.WindupUntil = timing.CurTime + TimeSpan.FromSeconds(0.4);

            // Kill through damage so MobThresholds keeps the mook dead.
            damageable.SetDamage(mook, new DamageSpecifier { DamageDict = { ["Blunt"] = 100000f } });
            Assert.That(mobState.IsDead(mook), Is.True, "mook must actually be dead before waiting");
        });

        await server.WaitRunTicks(45);

        await server.WaitAssertion(() =>
        {
            var leap = entMan.GetComponent<MookLeapComponent>(mook);
            var pos = entMan.System<SharedTransformSystem>().GetMapCoordinates(mook);
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(mook), Is.True, "mook must stay dead");
                Assert.That(leap.WindupUntil, Is.EqualTo(TimeSpan.Zero), "windup must be cleared on death");
                Assert.That(leap.Leaping, Is.False, "dead mook must not be leaping");
                Assert.That((pos.Position - mookStart.Position).LengthSquared(), Is.LessThan(0.05f),
                    "dead mook must not be thrown when its windup timer expires");
            });
        });

        EntityUid victim2 = default;
        var hpBefore = FixedPoint2.Zero;
        await server.WaitAssertion(() =>
        {
            var mook2 = entMan.SpawnEntity("MobLavalandMookWorker", mookStart.Offset(new Vector2(0, -4)));
            victim2 = entMan.SpawnEntity("TargetHuman", mookStart.Offset(new Vector2(2, -4)));
            entMan.AddComponent<MobStateComponent>(victim2);
            entMan.EnsureComponent<DamageGibImmuneComponent>(mook2);
            Assert.That(mobState.IsAlive(victim2), Is.True, "test dummy must be alive for combo hits");

            var leap2 = entMan.GetComponent<MookLeapComponent>(mook2);
            leap2.Leaping = true;
            hpBefore = entMan.GetComponent<DamageableComponent>(victim2).TotalDamage;
            var hit = new ThrowDoHitEvent(mook2, victim2, new ThrownItemComponent());
            entMan.EventBus.RaiseLocalEvent(mook2, ref hit);

            damageable.SetDamage(mook2, new DamageSpecifier { DamageDict = { ["Blunt"] = 100000f } });
            Assert.That(mobState.IsDead(mook2), Is.True, "second mook must be dead before combo timers fire");
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.GetComponent<DamageableComponent>(victim2).TotalDamage, Is.EqualTo(hpBefore),
                "combo hits scheduled before the mook died must not land after its death");
        });

        await pair.CleanReturnAsync();
    }
}
