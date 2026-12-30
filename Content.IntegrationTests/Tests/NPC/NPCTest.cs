// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Goobstation.Common.Gibbing;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.NPC;

[TestFixture]
public sealed class NPCTest
{
    [Test]
    public async Task CompoundRecursion()
    {
        var pool = await PoolManager.GetServerClient();
        var server = pool.Server;

        await server.WaitIdleAsync();

        var htnSystem = server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<HTNSystem>();
        var protoManager = server.ResolveDependency<IPrototypeManager>();

        await server.WaitAssertion(() =>
        {
            var counts = new Dictionary<string, int>();

            foreach (var compound in protoManager.EnumeratePrototypes<HTNCompoundPrototype>())
            {
                Count(compound, counts, htnSystem, protoManager);
                counts.Clear();
            }
        });

        await pool.CleanReturnAsync();
    }

    [Test]
    public async Task DeadNpcsDoNotWakeNearPlayers()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mobState = entMan.System<MobStateSystem>();
        var damageable = entMan.System<DamageableSystem>();
        var map = await pair.CreateTestMap();

        EntityUid player = default;
        EntityUid carp = default;
        EntityUid dragon = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            var maps = server.System<SharedMapSystem>();
            for (var x = 2; x <= 8; x++)
            for (var y = 2; y <= 8; y++)
                maps.SetTile(grid, gridComp, new Vector2i(x, y), map.Tile.Tile);

            var origin = new EntityCoordinates(grid, 5.5f, 5.5f);
            player = entMan.SpawnAtPosition("MobHuman", origin);
            server.PlayerMan.SetAttachedEntity(pair.Player!, player, true);
        });

        await server.WaitAssertion(() =>
        {
            var origin = new EntityCoordinates(map.Grid.Owner, 5.5f, 5.5f);

            carp = entMan.SpawnAtPosition("MobCarp", origin.Offset(new System.Numerics.Vector2(1f, 0f)));
            dragon = entMan.SpawnAtPosition("MobDragon", origin.Offset(new System.Numerics.Vector2(-1f, 0f)));
            entMan.EnsureComponent<DamageGibImmuneComponent>(carp);
            entMan.EnsureComponent<DamageGibImmuneComponent>(dragon);

            damageable.TryChangeDamage(carp, new DamageSpecifier { DamageDict = { ["Blunt"] = 10000f } }, ignoreResistances: true);
            damageable.TryChangeDamage(dragon, new DamageSpecifier { DamageDict = { ["Blunt"] = 10000f } }, ignoreResistances: true);

            Assert.That(mobState.IsDead(carp), Is.True);
            Assert.That(mobState.IsDead(dragon), Is.True);
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(carp), Is.False, "dead carp starts asleep");
            Assert.That(entMan.HasComponent<ActiveNPCComponent>(dragon), Is.False, "dead dragon starts asleep");
        });

        // NPCProximitySleepSystem checks every second and sees a living player right next to the bodies.
        await pair.RunTicksSync(70);

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(mobState.IsDead(carp), Is.True, "carp must stay dead");
                Assert.That(mobState.IsDead(dragon), Is.True, "dragon must stay dead");
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(carp), Is.False,
                    "dead space carp must not be woken by proximity sleep while a player is nearby");
                Assert.That(entMan.HasComponent<ActiveNPCComponent>(dragon), Is.False,
                    "dead space dragon must not be woken by proximity sleep while a player is nearby");
                Assert.That(entMan.GetComponent<HTNComponent>(carp).Plan, Is.Null);
                Assert.That(entMan.GetComponent<HTNComponent>(dragon).Plan, Is.Null);
                Assert.That(entMan.GetComponent<CombatModeComponent>(carp).IsInCombatMode, Is.False);
                Assert.That(entMan.GetComponent<CombatModeComponent>(dragon).IsInCombatMode, Is.False);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MissingRootTaskDoesNotStartPlanning()
    {
        var pool = await PoolManager.GetServerClient();
        var server = pool.Server;

        await server.WaitIdleAsync();

        var htnSystem = server.ResolveDependency<IEntitySystemManager>().GetEntitySystem<HTNSystem>();

        await server.WaitAssertion(() =>
        {
            var uid = server.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var htn = server.EntMan.AddComponent<HTNComponent>(uid);

            htnSystem.SetHTNEnabled((uid, htn), false);
            htnSystem.SetHTNEnabled((uid, htn), true);

            Assert.That(htn.PlanningJob, Is.Null);
        });

        await pool.CleanReturnAsync();
    }

    private static void Count(HTNCompoundPrototype compound, Dictionary<string, int> counts, HTNSystem htnSystem, IPrototypeManager protoManager)
    {
        foreach (var branch in compound.Branches)
        {
            foreach (var task in branch.Tasks)
            {
                if (task is HTNCompoundTask compoundTask)
                {
                    var count = counts.GetOrNew(compound.ID);
                    count++;

                    // Compound tasks marked with AllowRecursion are only evaluated once
                    if (counts.ContainsKey(compound.ID) && compound.AllowRecursion)
                        continue;

                    Assert.That(count, Is.LessThan(50));
                    counts[compound.ID] = count;
                    Count(protoManager.Index<HTNCompoundPrototype>(compoundTask.Task), counts, htnSystem, protoManager);
                }
            }
        }
    }
}
