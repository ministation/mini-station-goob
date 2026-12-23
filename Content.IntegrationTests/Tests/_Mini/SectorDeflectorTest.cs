// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.Shuttles.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorDeflectorTest
{
    private static EntityUid SpawnSmes(TestPair pair, TestMapData map, float charge)
    {
        var entMan = pair.Server.EntMan;
        var xform = pair.Server.System<SharedTransformSystem>();
        var battery = pair.Server.System<SharedBatterySystem>();
        var generator = entMan.SpawnEntity("SectorDeflectorGenerator", map.GridCoords);
        xform.AnchorEntity(generator);
        var smes = entMan.SpawnEntity("SMESBasicEmpty", map.GridCoords);
        xform.AnchorEntity(smes);
        battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), charge);
        return smes;
    }

    private static EntityUid SpawnBullet(TestPair pair, TestMapData map, SectorDeflectorComponent shield, float yOffset = 0f)
    {
        var entMan = pair.Server.EntMan;
        var physics = pair.Server.System<SharedPhysicsSystem>();
        var bullet = entMan.SpawnEntity("BulletPistol", new MapCoordinates(new Vector2(shield.Center.X - shield.Radius - 5f, shield.Center.Y + yOffset), map.MapId));
        var body = entMan.GetComponent<PhysicsComponent>(bullet);
        physics.SetLinearVelocity(bullet, Vector2.UnitX * 25f, body: body);
        return bullet;
    }

    [Test]
    public async Task ProjectileNeedsPower()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var battery = server.System<SharedBatterySystem>();
        var xform = server.System<SharedTransformSystem>();
        var physics = server.System<SharedPhysicsSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid bullet = default;
        EntityUid smes = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            smes = SpawnSmes(pair, map, 0f);
            Assert.That(power.TryPower(map.Grid, shield), Is.False);
            bullet = SpawnBullet(pair, map, shield);
        });

        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(0), "powerless shield must not intercept");
            if (entMan.EntityExists(bullet))
                entMan.QueueDeleteEntity(bullet);
            battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 1_000_000f);
            Assert.That(power.TryPower(map.Grid, shield), Is.True);
            // Offset the shot so it clearly misses the station grid but crosses the shield circle.
            bullet = SpawnBullet(pair, map, shield, yOffset: 4f);
        });

        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(0), "bullets must pass through the shield");
            Assert.That(entMan.EntityExists(bullet), Is.True);
            var bulletPos = xform.GetWorldPosition(bullet);
            var shieldCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            Assert.That(bulletPos.X, Is.GreaterThan(shieldCenter.X), "bullet must fly through the shield circle");
        });

        EntityUid grenade = default;
        await server.WaitAssertion(() =>
        {
            grenade = entMan.SpawnEntity("BulletGrenadeBlast", new MapCoordinates(new Vector2(shield.Center.X - shield.Radius - 5f, shield.Center.Y), map.MapId));
            var grenadeBody = entMan.GetComponent<PhysicsComponent>(grenade);
            physics.SetLinearVelocity(grenade, Vector2.UnitX * 25f, body: grenadeBody);
        });

        await server.WaitRunTicks(20);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(grenade), Is.True, "grenade shell must bounce, not disappear");
            Assert.That(shield.Hits, Is.EqualTo(1));
            var grenadeBody = entMan.GetComponent<PhysicsComponent>(grenade);
            var shieldCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            var radial = xform.GetWorldPosition(grenade) - shieldCenter;
            Assert.That(radial.Length(), Is.GreaterThan(shield.Radius));
            Assert.That(Vector2.Dot(grenadeBody.LinearVelocity, radial), Is.GreaterThan(0f), "grenade must fly back outward");
        });

        await server.WaitRunTicks(45);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Charge, Is.LessThan(1_000_000f), "shield must drain SMES charge");
            Assert.That(shield.SmesCount, Is.EqualTo(1));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShuttleSpeedThreshold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid shuttle = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            SpawnSmes(pair, map, 1_000_000f);
            Assert.That(server.System<SectorDeflectorPowerSystem>().TryPower(map.Grid, shield), Is.True);
            shuttle = SpawnShuttle(pair, map, shield, 9.99f);
        });

        await server.WaitRunTicks(15);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(0), "shuttle below 10 m/s must pass the shield");
            Assert.That(entMan.GetComponent<PhysicsComponent>(shuttle).LinearVelocity.Length(), Is.LessThan(10f));
            entMan.QueueDeleteEntity(shuttle);
            shuttle = SpawnShuttle(pair, map, shield, 25f);
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(1), "fast shuttle must be deflected at the shield boundary");
            var body = entMan.GetComponent<PhysicsComponent>(shuttle);
            var center = Vector2.Transform(entMan.GetComponent<MapGridComponent>(shuttle).LocalAABB.Center, xform.GetWorldMatrix(shuttle));
            var radial = center - Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            Assert.That(radial.Length(), Is.GreaterThan(shield.Radius), "shuttle must stay outside the shield");
            Assert.That(body.LinearVelocity.Length(), Is.GreaterThan(1f), "shuttle must bounce off the shield");
            Assert.That(Vector2.Dot(body.LinearVelocity, radial), Is.GreaterThan(0f), "shuttle bounce must point outward");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShuttleInsideFieldIsNotBouncedAtHull()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid shuttle = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            shield.Outpost = true;
            deflector.RefreshBounds(map.Grid, shield);

            var grid = maps.CreateGridEntity(map.MapId);
            shuttle = grid.Owner;
            maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);
            var shieldCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            var shipCenter = Vector2.Transform(grid.Comp.LocalAABB.Center, xform.GetWorldMatrix(shuttle));
            // Spawn the shuttle already inside the field and fly it straight into the station hull.
            xform.SetWorldPosition(shuttle, xform.GetWorldPosition(shuttle) + shieldCenter + new Vector2(5f, 0f) - shipCenter);
            var body = entMan.GetComponent<PhysicsComponent>(shuttle);
            physics.SetLinearDamping(shuttle, body, 0f);
            physics.SetLinearVelocity(shuttle, -Vector2.UnitX * 12f, body: body);
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(0),
                "a shuttle that is already inside the field must not be deflected at the hull");
        });
        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnShuttle(TestPair pair, TestMapData map, SectorDeflectorComponent shield, float speed)
    {
        var entMan = pair.Server.EntMan;
        var physics = pair.Server.System<SharedPhysicsSystem>();
        var xform = pair.Server.System<SharedTransformSystem>();
        var maps = pair.Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        var shuttle = grid.Owner;
        maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);
        xform.SetWorldPosition(shuttle, new Vector2(shield.Center.X - shield.Radius - 3f, shield.Center.Y));
        var body = entMan.GetComponent<PhysicsComponent>(shuttle);
        physics.SetLinearDamping(shuttle, body, 0f);
        physics.SetLinearVelocity(shuttle, Vector2.UnitX * speed, body: body);
        return shuttle;
    }

    [Test]
    public async Task BridgeConsolePlaced()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var placement = server.System<SectorDeflectorPlacementSystem>();

        await server.WaitAssertion(() =>
        {
            for (var x = -3; x <= 3; x++)
            {
                for (var y = -3; y <= 3; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            entMan.SpawnEntity("ComputerComms", map.GridCoords);
            placement.Place(map.Grid.Owner);
            var generators = new List<EntityUid>();
            var query = entMan.EntityQueryEnumerator<DeflectorGeneratorComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var transform))
            {
                if (transform.GridUid == map.Grid.Owner && transform.Anchored)
                    generators.Add(uid);
            }

            Assert.That(generators, Has.Count.EqualTo(3));
            var shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            var power = server.System<SectorDeflectorPowerSystem>();
            var smes = entMan.SpawnEntity("SMESBasicEmpty", map.GridCoords);
            server.System<SharedTransformSystem>().AnchorEntity(smes);
            server.System<SharedBatterySystem>().SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 1_000_000f);
            for (var i = 0; i < generators.Count; i++)
            {
                entMan.DeleteEntity(generators[i]);
                Assert.That(power.TryPower(map.Grid, shield), Is.EqualTo(i < 2));
            }
        });

        await server.WaitAssertion(() =>
        {
            var consoles = entMan.EntityQuery<MetaDataComponent>()
                .Count(meta => meta.EntityPrototype?.ID == "ComputerSectorDeflector");
            Assert.That(consoles, Is.EqualTo(1), "bridge must receive one deflector console");
        });
        await pair.CleanReturnAsync();
    }
}
