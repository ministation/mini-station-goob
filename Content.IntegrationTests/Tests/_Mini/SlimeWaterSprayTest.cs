// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Shared.Xenobiology.Components;
using Content.Server.NPC.HTN;
using Content.Shared.Damage.Components;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Slimes spawned by xenobiology markers used to initialize in nullspace, which leaves their
/// physics body non-collidable on the grid; water vapor then passed through them harmlessly.
/// </summary>
[TestFixture]
public sealed class SlimeWaterSprayTest
{
    [Test]
    public async Task SpawnerSlimeDiesInWaterSpray()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var transform = server.System<SharedTransformSystem>();
        var mapSys = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()[ "Plating" ];
        await server.WaitPost(() =>
        {
            foreach (var x in Enumerable.Range(0, 6))
            foreach (var y in Enumerable.Range(0, 3))
                mapSys.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
        });

        var origin = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        var user = EntityUid.Invalid;
        var ext = EntityUid.Invalid;
        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", origin);
            entMan.SpawnEntity("XenobioSlimeBabySpawner", map.GridCoords.Offset(new Vector2(2.5f, 0.5f)));
            ext = entMan.SpawnEntity("FireExtinguisher", origin);
        });
        await pair.RunTicksSync(20);

        var slime = EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var query = entMan.EntityQueryEnumerator<SlimeComponent, DamageableComponent>();
            var found = new List<EntityUid>();
            while (query.MoveNext(out var uid, out _, out _))
                found.Add(uid);
            Assert.That(found.Count, Is.EqualTo(1), "the marker must turn into one slime");
            slime = found[0];

            // Keep the target stationary so the test only checks collision and damage, not AI movement.
            if (entMan.TryGetComponent<HTNComponent>(slime, out _))
                entMan.RemoveComponent<HTNComponent>(slime);

            var physics = entMan.GetComponent<PhysicsComponent>(slime);
            Assert.That(physics.CanCollide, Is.True, "a spawned slime must be collidable so sprays and projectiles can hit it");
            Assert.That(entMan.System<ItemToggleSystem>().TryActivate(ext), Is.True);
        });

        var mobs = server.System<MobStateSystem>();
        for (var shot = 1; shot <= 6; shot++)
        {
            await server.WaitAssertion(() =>
            {
                // The standalone extinguisher is pushed away in the weightless test map; a held one follows the player.
                transform.SetCoordinates(ext, origin);
                var ev = new AfterInteractEvent(user, ext, slime,
                    entMan.GetComponent<TransformComponent>(slime).Coordinates, canReach: true);
                entMan.EventBus.RaiseLocalEvent(ext, ev);
            });
            await pair.RunTicksSync(70);
            await server.WaitAssertion(() =>
            {
                var damage = entMan.GetComponent<DamageableComponent>(slime).Damage;
                if (shot == 1)
                {
                    Assert.That(damage.DamageDict.TryGetValue("Caustic", out var caustic) && caustic > 0, Is.True,
                        "water vapor must reach the slime and deal caustic damage");
                }
            });
        }

        await server.WaitAssertion(() =>
            Assert.That(mobs.IsAlive(slime), Is.False, "water from the fire extinguisher must kill the slime"));
        await pair.CleanReturnAsync();
    }
}
