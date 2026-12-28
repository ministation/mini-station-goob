// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mono.Radar;
using Content.Server._Mini.TypanWar;
using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared._Mono.Radar;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.NPC.Systems;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorDeflectorTest
{
    private const string PirateFaction = "NFPirate";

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

    private static EntityUid CreateShuttleGrid(TestPair pair, TestMapData map, Vector2 position)
    {
        var maps = pair.Server.System<SharedMapSystem>();
        var xform = pair.Server.System<SharedTransformSystem>();
        var grid = maps.CreateGridEntity(map.MapId);
        for (var x = 0; x < 2; x++)
        {
            for (var y = 0; y < 2; y++)
                maps.SetTile(grid, new Vector2i(x, y), map.Tile.Tile);
        }

        xform.SetWorldPosition(grid.Owner, position);
        return grid.Owner;
    }

    private static EntityUid SpawnSmesAt(TestPair pair, EntityCoordinates coords, float charge)
    {
        var entMan = pair.Server.EntMan;
        var xform = pair.Server.System<SharedTransformSystem>();
        var battery = pair.Server.System<SharedBatterySystem>();
        var smes = entMan.SpawnEntity("SMESBasicEmpty", coords);
        xform.AnchorEntity(smes);
        battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), charge);
        return smes;
    }

    private static SectorDeflectorComponent AddShuttleShield(TestPair pair, EntityUid shuttle)
    {
        var entMan = pair.Server.EntMan;
        var deflector = pair.Server.System<SectorDeflectorSystem>();
        var shield = entMan.AddComponent<SectorDeflectorComponent>(shuttle);
        shield.ShuttleTier = 1;
        deflector.RefreshBounds(shuttle, shield);
        return shield;
    }


    private static GasMixture? TileAir(TestPair pair, EntityUid room, EntityUid mapUid, Vector2i tile, bool excite = false)
    {
        var atmos = pair.Server.System<AtmosphereSystem>();
        var grid = new Entity<GridAtmosphereComponent?, GasTileOverlayComponent?>(room, null, null);
        var map = new Entity<MapAtmosphereComponent?>(mapUid, null);
        return atmos.GetTileMixture(grid, map, tile, excite);
    }

    private static float RoomOxygen(TestPair pair, EntityUid room, EntityUid mapUid, int width)
    {
        var total = 0f;
        for (var x = 0; x < width; x++)
            total += TileAir(pair, room, mapUid, new Vector2i(x, 0), excite: true)?.GetMoles(Gas.Oxygen) ?? 0f;
        return total;
    }

    private static void FillRoomAir(TestPair pair, EntityUid room, EntityUid mapUid, int width)
    {
        for (var x = 0; x < width; x++)
        {
            var air = TileAir(pair, room, mapUid, new Vector2i(x, 0), excite: true);
            if (air == null)
                continue;
            air.Clear();
            air.Temperature = Atmospherics.T20C;
            air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
            air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        }
    }

    private static void RunAtmosCycles(TestPair pair, EntityUid room, EntityUid mapUid, int cycles)
    {
        var entMan = pair.Server.EntMan;
        var atmos = pair.Server.System<AtmosphereSystem>();
        var processEnt = new Entity<GridAtmosphereComponent, GasTileOverlayComponent, MapGridComponent, TransformComponent>(
            room,
            entMan.GetComponent<GridAtmosphereComponent>(room),
            entMan.GetComponent<GasTileOverlayComponent>(room),
            entMan.GetComponent<MapGridComponent>(room),
            entMan.GetComponent<TransformComponent>(room));
        var mapEnt = new Entity<MapAtmosphereComponent?>(mapUid, null);
        for (var i = 0; i < cycles; i++)
            atmos.RunProcessingFull(processEnt, mapEnt, atmos.AtmosTickRate);
    }

    private static void SetupPoweredShield(TestPair pair, TestMapData map, out SectorDeflectorComponent shield, out EntityUid smes)
    {
        var entMan = pair.Server.EntMan;
        var deflector = pair.Server.System<SectorDeflectorSystem>();
        var power = pair.Server.System<SectorDeflectorPowerSystem>();
        var room = map.Grid.Owner;
        shield = entMan.AddComponent<SectorDeflectorComponent>(room);
        deflector.RefreshBounds(room, shield);
        smes = SpawnSmes(pair, map, 1_000_000f);
        Assert.That(power.TryPower(room, shield), Is.True);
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
    public async Task StationShieldProtectsHullFromDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        var battery = server.System<SharedBatterySystem>();
        var damageable = server.System<DamageableSystem>();
        var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");

        EntityUid wall = default;
        EntityUid attacker = default;
        EntityUid fridge = default;
        EntityUid mob = default;
        EntityUid smes = default;
        SectorDeflectorComponent shield = default!;

        await server.WaitAssertion(() =>
        {
            for (var x = 0; x < 2; x++)
            {
                for (var y = 0; y < 2; y++)
                    maps.SetTile(map.Grid.Owner, map.Grid.Comp, new Vector2i(x, y), map.Tile.Tile);
            }

            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            smes = SpawnSmes(pair, map, 1_000_000f);
            wall = entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            attacker = entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 0.5f)));
            fridge = entMan.SpawnEntity("SmartFridge", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 1.5f)));
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(map.Grid.Owner, new Vector2(1.5f, 1.5f)));
            Assert.That(power.TryPower(map.Grid, shield), Is.True, "charged station must power its shield");
        });

        await server.WaitAssertion(() =>
        {
            var wallDamage = entMan.GetComponent<DamageableComponent>(wall);
            damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 50), true);
            Assert.That(wallDamage.TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "powered station shield must absorb external hull damage");

            damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 50), true, origin: attacker);
            Assert.That(wallDamage.TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "powered station shield must absorb hull damage from an attacker on the same grid");

            var fridgeDamage = entMan.GetComponent<DamageableComponent>(fridge);
            damageable.TryChangeDamage((fridge, fridgeDamage), new DamageSpecifier(blunt, 10), true);
            Assert.That(fridgeDamage.TotalDamage, Is.GreaterThan(FixedPoint2.Zero),
                "station shield must not protect interior non-hull machinery");

            var mobDamage = entMan.GetComponent<DamageableComponent>(mob);
            damageable.TryChangeDamage((mob, mobDamage), new DamageSpecifier(blunt, 10), true);
            Assert.That(mobDamage.TotalDamage, Is.GreaterThan(FixedPoint2.Zero),
                "station shield must not protect mobs");
        });

        await server.WaitAssertion(() =>
        {
            var wallDamage = entMan.GetComponent<DamageableComponent>(wall);
            battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 0f);
            Assert.That(power.TryPower(map.Grid, shield), Is.False, "shield must switch off without power");
            damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 20), true);
            Assert.That(wallDamage.TotalDamage, Is.GreaterThan(FixedPoint2.Zero),
                "hull damage must pass through when the station shield is unpowered");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationShieldAbsorbsHullCollisionInsideField()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var maps = server.System<SharedMapSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid shuttle = default;
        EntityUid stationWall = default;
        EntityUid rammerWall = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            shield.Outpost = true;
            maps.SetTile(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero, map.Tile.Tile);
            deflector.RefreshBounds(map.Grid, shield);
            stationWall = entMan.SpawnEntity("WallSolid", new EntityCoordinates(map.Grid.Owner, new Vector2(0.5f, 0.5f)));
            xform.AnchorEntity(stationWall);
            Assert.That(power.TryPower(map.Grid, shield), Is.True, "outpost station shield must be powered");

            var grid = maps.CreateGridEntity(map.MapId);
            shuttle = grid.Owner;
            maps.SetTile(grid, Vector2i.Zero, map.Tile.Tile);
            entMan.EnsureComponent<ShuttleComponent>(shuttle);
            rammerWall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(shuttle, 0.5f, 0.5f));
            xform.AnchorEntity(rammerWall);
            var shieldCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            var shipCenter = Vector2.Transform(grid.Comp.LocalAABB.Center, xform.GetWorldMatrix(shuttle));
            // Spawn the shuttle already inside the field and fly it straight into the station hull.
            xform.SetWorldPosition(shuttle, xform.GetWorldPosition(shuttle) + shieldCenter + new Vector2(5f, 0f) - shipCenter);
            var body = entMan.GetComponent<PhysicsComponent>(shuttle);
            physics.SetLinearDamping(shuttle, body, 0f);
            physics.SetLinearVelocity(shuttle, -Vector2.UnitX * 30f, body: body);
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(0),
                "station shield must not count a collision inside the field as a deflection");
            Assert.That(power.TryAbsorbImpact(map.Grid, 1000f), Is.True,
                "powered station shield must absorb a collision on the station grid");
            Assert.That(power.TryAbsorbImpact(shuttle, 1000f), Is.False,
                "the rammer without its own shield must still take its own impact");
            Assert.That(shield.Hits, Is.EqualTo(0),
                "absorbing a station hull collision must not count as a deflection");
            Assert.That(entMan.GetComponent<DamageableComponent>(stationWall).TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "powered station shield must absorb a collision before it damages the station hull");
            var rammerDamaged = !entMan.EntityExists(rammerWall) ||
                entMan.TryGetComponent<DamageableComponent>(rammerWall, out var rammerDamage) &&
                rammerDamage.TotalDamage > FixedPoint2.Zero;
            var rammerSlowed = entMan.TryGetComponent<PhysicsComponent>(shuttle, out var shuttleBody) &&
                shuttleBody.LinearVelocity.Length() < 29f;
            Assert.That(rammerDamaged || rammerSlowed, Is.True,
                "the collision must still act on the rammer shuttle");
            Assert.That(maps.TryGetTileRef(map.Grid.Owner, map.Grid.Comp, Vector2i.Zero, out var stationTile) &&
                !stationTile.Tile.IsEmpty, Is.True, "station tile must survive the collision");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationShieldStopsExplosionTileBreaks()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        var battery = server.System<SharedBatterySystem>();
        var explosions = server.System<ExplosionSystem>();
        var proto = server.ResolveDependency<IPrototypeManager>().Index<ExplosionPrototype>("Default");
        SectorDeflectorComponent shield = default!;
        EntityUid smes = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            smes = SpawnSmes(pair, map, 1_000_000f);
            Assert.That(power.TryPower(map.Grid, shield), Is.True);

            var brokenTiles = new List<(Vector2i GridIndices, Tile Tile)>();
            // Vacuum creation is enabled so Plating can break down to Lattice, as in a regular explosion.
            explosions.DamageFloorTile(map.Tile, 30f, 3, true, brokenTiles, proto);
            Assert.That(brokenTiles, Is.Empty, "powered station shield must keep explosion from breaking floor tiles");
        });

        await server.WaitAssertion(() =>
        {
            battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 0f);
            Assert.That(power.TryPower(map.Grid, shield), Is.False);

            var brokenTiles = new List<(Vector2i GridIndices, Tile Tile)>();
            explosions.DamageFloorTile(map.Tile, 30f, 3, true, brokenTiles, proto);
            Assert.That(brokenTiles, Is.Not.Empty, "unpowered shield must let explosions break floor tiles");
        });
        await pair.CleanReturnAsync();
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

    [Test]
    public async Task ShuttleShieldAbsorbsDamageAndUsesEnergy()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var xform = server.System<SharedTransformSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        var battery = server.System<SharedBatterySystem>();
        var damageable = server.System<DamageableSystem>();
        var blunt = server.ResolveDependency<IPrototypeManager>().Index<DamageTypePrototype>("Blunt");

        EntityUid shuttle = default;
        EntityUid wall = default;
        EntityUid attacker = default;
        EntityUid smes = default;
        SectorDeflectorComponent shield = default!;

        await server.WaitAssertion(() =>
        {
            shuttle = CreateShuttleGrid(pair, map, new Vector2(100f, 100f));
            wall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(shuttle, 0.5f, 0.5f));
            xform.AnchorEntity(wall);
            attacker = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(shuttle, 1.5f, 0.5f));
            xform.AnchorEntity(attacker);
            smes = SpawnSmesAt(pair, new EntityCoordinates(shuttle, 1.5f, 1.5f), 500_000f);
            shield = AddShuttleShield(pair, shuttle);
            Assert.That(power.TryPower(shuttle, shield), Is.True, "charged shuttle must power its shield");
            Assert.That(shield.BufferCapacity, Is.EqualTo(SectorDeflectorComponent.ShuttleShieldCapacity));
        });

        await server.WaitAssertion(() =>
        {
            var wallDamage = entMan.GetComponent<DamageableComponent>(wall);
            var smesBattery = entMan.GetComponent<BatteryComponent>(smes);
            var chargeBefore = shield.Charge;
            var smesBefore = battery.GetCharge((smes, smesBattery));

            damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 50), true);

            Assert.Multiple(() =>
            {
                Assert.That(wallDamage.TotalDamage, Is.EqualTo(FixedPoint2.Zero), "active shield must absorb external hull damage");
                Assert.That(shield.Charge, Is.LessThan(chargeBefore), "absorbing a hit must drain shield energy");
                Assert.That(battery.GetCharge((smes, smesBattery)), Is.LessThan(smesBefore), "grid battery must pay for the shield first");
                Assert.That(shield.Hits, Is.EqualTo(1));
            });

            chargeBefore = shield.Charge;
            Assert.That(power.TryAbsorbImpact(shuttle, 1000f), Is.True, "active shield must absorb a hull collision");
            Assert.That(shield.Charge, Is.LessThan(chargeBefore), "collision absorption must drain shield energy");

            var internalDamage = damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 10), true, origin: attacker);
            Assert.That(internalDamage, Is.True, "damage from inside the shuttle must pass through");
            Assert.That(wallDamage.TotalDamage, Is.GreaterThan(FixedPoint2.Zero), "internal damage must be applied");
        });

        await server.WaitAssertion(() =>
        {
            var wallDamage = entMan.GetComponent<DamageableComponent>(wall);
            var smesBattery = entMan.GetComponent<BatteryComponent>(smes);
            battery.SetCharge((smes, smesBattery), 0f);
            shield.BufferCharge = 0f;
            Assert.That(power.TryPower(shuttle, shield), Is.False, "shield must switch off without energy");

            var before = wallDamage.TotalDamage;
            damageable.TryChangeDamage((wall, wallDamage), new DamageSpecifier(blunt, 20), true);
            Assert.That(wallDamage.TotalDamage, Is.GreaterThan(before), "damage must pass through when the shield has no energy");
        });

        await server.WaitRunTicks(60);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.BufferCharge, Is.GreaterThan(0f), "shuttle shield buffer must regenerate passively");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShuttleShieldInterceptsMeteor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid shuttle = default;
        EntityUid wall = default;
        EntityUid meteor = default;

        await server.WaitAssertion(() =>
        {
            shuttle = CreateShuttleGrid(pair, map, new Vector2(100f, 100f));
            wall = entMan.SpawnEntity("WallShuttle", new EntityCoordinates(shuttle, 0.5f, 0.5f));
            xform.AnchorEntity(wall);
            shield = AddShuttleShield(pair, shuttle);
            Assert.That(power.TryPower(shuttle, shield), Is.True, "shuttle shield must run on its internal buffer without a SMES");

            var center = Vector2.Transform(shield.Center, xform.GetWorldMatrix(shuttle));
            meteor = entMan.SpawnEntity("MeteorSmall", new MapCoordinates(center - new Vector2(shield.Radius + 3f, 0f), map.MapId));
            physics.SetLinearVelocity(meteor, Vector2.UnitX * 25f, body: entMan.GetComponent<PhysicsComponent>(meteor));
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(meteor), Is.False, "active shuttle shield must destroy an incoming meteor");
            Assert.That(shield.Hits, Is.GreaterThanOrEqualTo(1), "shield must register the meteor interception");
            // Passive buffer regeneration can refill the charge before this assertion, so spend energy explicitly.
            Assert.That(power.TryIntercept(shuttle, shield, 100f), Is.True, "charged shuttle shield must intercept");
            Assert.That(shield.BufferCharge, Is.LessThan(SectorDeflectorComponent.ShuttleShieldCapacity), "interception must spend energy");
            Assert.That(entMan.GetComponent<DamageableComponent>(wall).TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "a meteor must not damage the hull while the shield has energy");
        });

        await server.WaitAssertion(() =>
        {
            shield.BufferCharge = 0f;
            Assert.That(power.TryPower(shuttle, shield), Is.False);
            meteor = entMan.SpawnEntity("MeteorSmall", new MapCoordinates(xform.GetWorldPosition(wall), map.MapId));
        });

        await server.WaitRunTicks(30);
        await server.WaitAssertion(() =>
        {
            var damaged = !entMan.EntityExists(wall) ||
                entMan.GetComponent<DamageableComponent>(wall).TotalDamage > FixedPoint2.Zero;
            Assert.That(damaged, Is.True, "a meteor must damage the hull when the shield has no energy");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StationShieldDrawIsReduced()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        SectorDeflectorComponent shield = default!;

        Assert.That(SectorDeflectorPowerSystem.PowerDraw, Is.InRange(3_000f, 7_000f));

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            SpawnSmes(pair, map, 1_000_000f);
            Assert.That(power.TryPower(map.Grid, shield), Is.True);
        });

        await server.WaitRunTicks(45);
        await server.WaitAssertion(() =>
        {
            var drained = 1_000_000f - shield.Charge;
            Assert.That(drained, Is.GreaterThan(0f), "station shield must still draw power");
            Assert.That(drained, Is.LessThan(15_000f), "station shield must draw much less than the old 15 kW");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task RadarShowsActiveDeflectorFields()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        var blips = server.System<RadarBlipSystem>();
        var xform = server.System<SharedTransformSystem>();
        var factions = server.System<NpcFactionSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid radar = default;
        EntityUid smes = default;
        Vector2 radarPos = default;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            smes = SpawnSmes(pair, map, 1_000_000f);
            Assert.That(power.TryPower(map.Grid, shield), Is.True);

            radar = entMan.SpawnEntity("ComputerRadar", map.GridCoords);
            radarPos = xform.GetWorldPosition(radar);
        });

        await server.WaitAssertion(() =>
        {
            var gridNet = entMan.GetNetEntity(map.Grid);
            var report = blips.AssembleBlipsReport(radar, null);
            var rings = report.Where(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet).ToList();
            Assert.That(rings, Has.Count.EqualTo(1), "active deflector must be reported as one radar ring");
            var ring = rings[0];
            Assert.Multiple(() =>
            {
                Assert.That(ring.Position, Is.EqualTo(shield.Center));
                Assert.That(ring.Scale, Is.EqualTo(shield.Radius));
                Assert.That(ring.Color, Is.EqualTo(SectorDeflectorHitEvent.GetShieldColor(false, false)));
            });

            shield.Typan = true;
            var typanRing = blips.AssembleBlipsReport(radar, null)
                .Single(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet);
            Assert.That(typanRing.Color, Is.EqualTo(SectorDeflectorHitEvent.GetShieldColor(true, false)));
            shield.Typan = false;

            // Pirate shields are yellow, regardless of the outpost flag.
            var pirateColor = SectorDeflectorHitEvent.GetShieldColor(false, true, pirate: true);
            Assert.Multiple(() =>
            {
                Assert.That(pirateColor.R, Is.GreaterThan(0.8f), "pirate shield color must be yellow (red channel)");
                Assert.That(pirateColor.G, Is.GreaterThan(0.6f), "pirate shield color must be yellow (green channel)");
                Assert.That(pirateColor.B, Is.LessThan(0.4f), "pirate shield color must be yellow (blue channel)");
                Assert.That(pirateColor, Is.Not.EqualTo(SectorDeflectorHitEvent.GetShieldColor(true, false)),
                    "pirate shield must not reuse the Typan red");
                Assert.That(pirateColor, Is.Not.EqualTo(SectorDeflectorHitEvent.GetShieldColor(false, true)),
                    "pirate shield must not reuse the outpost green");
                Assert.That(pirateColor, Is.Not.EqualTo(SectorDeflectorHitEvent.GetShieldColor(false, false)),
                    "pirate shield must not reuse the station blue");
            });

            shield.Outpost = true;
            shield.Pirate = true;
            var pirateMob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            factions.AddFaction(pirateMob, PirateFaction);
            var pirateRing = blips.AssembleBlipsReport(radar, null, actor: pirateMob)
                .Single(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet);
            Assert.That(pirateRing.Color, Is.EqualTo(pirateColor),
                "pirate deflector must be reported as a yellow radar ring");
            Assert.That(blips.AssembleBlipsReport(radar, null)
                .Any(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet), Is.False,
                "non-pirates must not see the pirate deflector ring");
            shield.Outpost = false;
            shield.Pirate = false;
        });

        // A ring can reach the radar view even when its center is outside MaxRange.
        await server.WaitAssertion(() =>
        {
            var radarComp = entMan.GetComponent<RadarConsoleComponent>(radar);
            var gridNet = entMan.GetNetEntity(map.Grid);
            var center = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));

            xform.SetWorldPosition(radar, center + new Vector2(radarComp.MaxRange + shield.Radius - 2f, 0f));
            var near = blips.AssembleBlipsReport(radar, null);
            Assert.That(near.Any(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet), Is.True,
                "ring edge within radar range must still be reported");

            xform.SetWorldPosition(radar, center + new Vector2(radarComp.MaxRange + shield.Radius + 5f, 0f));
            var far = blips.AssembleBlipsReport(radar, null);
            Assert.That(far.Any(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet), Is.False,
                "ring fully outside radar range must be culled");
        });

        // A powerless deflector disappears from the radar.
        await server.WaitAssertion(() =>
        {
            xform.SetWorldPosition(radar, radarPos);
            var gridNet = entMan.GetNetEntity(map.Grid);
            server.System<SharedBatterySystem>().SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 0f);
            Assert.That(power.TryPower(map.Grid, shield), Is.False);
            var report = blips.AssembleBlipsReport(radar, null);
            Assert.That(report.Any(b => b.Shape == RadarBlipShape.Ring && b.Grid == gridNet), Is.False,
                "powerless deflector must not be shown on radar");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShipProjectilesReflectOffActiveShieldAndDrainHp()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var physics = server.System<SharedPhysicsSystem>();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var power = server.System<SectorDeflectorPowerSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid projectile = default;
        Vector2 shieldCenter = default;
        var maxHp = 0f;

        await server.WaitAssertion(() =>
        {
            shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            deflector.RefreshBounds(map.Grid, shield);
            SpawnSmes(pair, map, 1_000_000f);
            Assert.That(power.TryPower(map.Grid, shield), Is.True);
            Assert.That(shield.MaxHealth, Is.InRange(SectorDeflectorComponent.StationShieldMinHp, SectorDeflectorComponent.StationShieldMaxHp));
            Assert.That(shield.Health, Is.EqualTo(shield.MaxHealth), "powered shield starts at full HP");
            maxHp = shield.MaxHealth;
            shieldCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid));
            projectile = entMan.SpawnEntity("BulletShuttleMachineGun",
                new MapCoordinates(shieldCenter - new Vector2(shield.Radius + 3f, 0f), map.MapId));
            physics.SetLinearVelocity(projectile, Vector2.UnitX * 40f, body: entMan.GetComponent<PhysicsComponent>(projectile));
        });

        await server.WaitRunTicks(25);
        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(projectile), Is.True, "ship projectile must bounce, not disappear");
            Assert.That(shield.Hits, Is.EqualTo(1), "active shield must intercept the ship projectile");
            Assert.That(shield.Health, Is.EqualTo(maxHp - 86f).Within(0.1f), "HP cost must match the projectile damage");
            var body = entMan.GetComponent<PhysicsComponent>(projectile);
            var radial = xform.GetWorldPosition(projectile) - shieldCenter;
            Assert.That(radial.Length(), Is.GreaterThan(shield.Radius), "reflected projectile must be outside the field");
            Assert.That(Vector2.Dot(body.LinearVelocity, radial), Is.GreaterThan(0f), "reflected projectile must fly outward");

            // An overloaded shield stops reflecting until it recovers.
            Assert.That(power.TryIntercept(map.Grid, shield, shield.Health), Is.True);
            Assert.That(shield.IsActive, Is.False);
            projectile = entMan.SpawnEntity("BulletShuttleMachineGun",
                new MapCoordinates(shieldCenter - new Vector2(shield.Radius + 3f, 0f), map.MapId));
            physics.SetLinearVelocity(projectile, Vector2.UnitX * 40f, body: entMan.GetComponent<PhysicsComponent>(projectile));
        });

        await server.WaitRunTicks(25);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Hits, Is.EqualTo(1), "overloaded shield must let ship projectiles through");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShieldHpScalesWithSizeAndRecovers()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(8f, 8f, 1), Is.InRange(SectorDeflectorComponent.ShuttleShieldMinHp, SectorDeflectorComponent.ShuttleShieldMaxHp));
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(40f, 40f, 1), Is.EqualTo(SectorDeflectorComponent.ShuttleShieldMaxHp));
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(40f, 40f, 1),
                Is.GreaterThan(SectorDeflectorComponent.ComputeMaxHealth(8f, 8f, 1)),
                "larger shuttles must get more shield HP");
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(8f, 8f, 0), Is.InRange(SectorDeflectorComponent.StationShieldMinHp, SectorDeflectorComponent.StationShieldMaxHp));
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(300f, 300f, 0), Is.EqualTo(SectorDeflectorComponent.StationShieldMaxHp));
            Assert.That(SectorDeflectorComponent.ComputeMaxHealth(300f, 300f, 0),
                Is.GreaterThan(SectorDeflectorComponent.ComputeMaxHealth(8f, 8f, 0)),
                "larger stations must get more shield HP");
        });

        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid shuttle = default;
        SectorDeflectorComponent shield = default!;

        await server.WaitAssertion(() =>
        {
            shuttle = CreateShuttleGrid(pair, map, new Vector2(100f, 100f));
            shield = AddShuttleShield(pair, shuttle);
            Assert.That(power.TryPower(shuttle, shield), Is.True);
            Assert.That(shield.MaxHealth, Is.InRange(SectorDeflectorComponent.ShuttleShieldMinHp, SectorDeflectorComponent.ShuttleShieldMaxHp));
            Assert.That(shield.Health, Is.EqualTo(shield.MaxHealth), "powered shuttle shield starts at full HP");
            Assert.That(shield.RecoveryTime, Is.EqualTo(SectorDeflectorComponent.ShuttleShieldRecoveryTime));

            shield.RecoveryTime = 0.5f;
            Assert.That(power.TryIntercept(shuttle, shield, shield.Health), Is.True);
            Assert.That(shield.Health, Is.EqualTo(0f), "a full hit must deplete the shield");
            Assert.That(shield.Broken, Is.True, "a depleted shield must go offline for its recovery time");
            Assert.That(shield.IsActive, Is.False, "depleted shield must be inactive");
            Assert.That(power.TryIntercept(shuttle, shield, 1f), Is.False, "depleted shield must not intercept");
        });

        await server.WaitRunTicks(75);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.Health, Is.EqualTo(shield.MaxHealth).Within(0.1f), "recovery must restore the full pool");
            Assert.That(shield.Broken, Is.False, "shield must come back online after its recovery time");
            Assert.That(shield.IsActive, Is.True, "recovered shield must intercept again");
            Assert.That(power.TryIntercept(shuttle, shield, 1f), Is.True, "recovered shield must spend HP again");
            Assert.That(SectorDeflectorPowerSystem.GetRecoveryRemaining(shield, timing.CurTime), Is.GreaterThan(0f),
                "a damaged shield must report remaining recovery time");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShieldHoldsAtmosphereInBreachedRoom()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        var battery = server.System<SharedBatterySystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid smes = default;
        var room = map.Grid.Owner;

        await server.WaitAssertion(() => SetupPoweredShield(pair, map, out shield, out smes));
        await server.WaitRunTicks(5);

        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 40);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.IsActive, Is.True);
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.9f),
                "active shield must keep oxygen inside a breached grid");
        });

        await server.WaitAssertion(() =>
        {
            battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 0f);
            Assert.That(power.TryPower(room, shield), Is.False, "shield must turn off without power");
            Assert.That(shield.IsActive, Is.False);
        });
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 60);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.LessThan(Atmospherics.OxygenMolesStandard * 0.1f),
                "unpowered shield must let the breached room vent into space");
        });

        await server.WaitAssertion(() =>
        {
            battery.SetCharge((smes, entMan.GetComponent<BatteryComponent>(smes)), 1_000_000f);
            Assert.That(power.TryPower(room, shield), Is.True);
        });
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 40);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.IsActive, Is.True);
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.9f),
                "restored shield must seal the grid again");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OverloadedShieldReleasesAtmosphereAndReseals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        SectorDeflectorComponent shield = default!;
        EntityUid smes = default;
        var room = map.Grid.Owner;

        await server.WaitAssertion(() =>
        {
            SetupPoweredShield(pair, map, out shield, out smes);
            shield.RecoveryTime = 0.1f;
        });
        await server.WaitRunTicks(5);
        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 40);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.9f));
            Assert.That(power.TryIntercept(room, shield, shield.MaxHealth), Is.True);
            Assert.That(shield.Broken, Is.True);
            Assert.That(shield.IsActive, Is.False);
        });
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 60);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.LessThan(Atmospherics.OxygenMolesStandard * 0.1f),
                "overloaded shield must let the breached room vent into space");
        });

        await server.WaitRunTicks(75);
        await server.WaitAssertion(() =>
        {
            Assert.That(shield.IsActive, Is.True, "shield must recover after its recovery time");
        });
        await server.WaitRunTicks(3);
        await server.WaitPost(() =>
        {
            FillRoomAir(pair, room, map.MapUid, 1);
            RunAtmosCycles(pair, room, map.MapUid, 40);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(RoomOxygen(pair, room, map.MapUid, 1), Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.9f),
                "recovered shield must seal the grid again");
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShieldSpawnFillsBreathableAtmosphere()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var atmos = server.System<AtmosphereSystem>();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();

        await server.WaitAssertion(() =>
        {
            // A grid with no atmosphere component at all gets the standard breathable mix from the shield.
            var filledGrid = map.Grid.Owner;
            entMan.AddComponent<SectorDeflectorComponent>(filledGrid);
            Assert.That(entMan.HasComponent<GridAtmosphereComponent>(filledGrid), Is.True);
            Assert.That(entMan.HasComponent<GasTileOverlayComponent>(filledGrid), Is.True);
            var air = TileAir(pair, filledGrid, map.MapUid, new Vector2i(0, 0));
            Assert.That(air, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(air!.GetMoles(Gas.Oxygen), Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.5f));
                Assert.That(air.Pressure, Is.GreaterThan(Atmospherics.OneAtmosphere * 0.5f));
            });
            Assert.That(atmos.EnsureBreathableAtmosphere(filledGrid), Is.False, "filled grid must not be refilled");

            // Existing breathable air must be preserved as is.
            var preserved = maps.CreateGridEntity(map.MapId);
            xform.SetWorldPosition(preserved.Owner, new Vector2(50f, 50f));
            maps.SetTile(preserved, new Vector2i(0, 0), map.Tile.Tile);
            var preservedAtmos = entMan.AddComponent<GridAtmosphereComponent>(preserved.Owner);
            var preservedMapGrid = entMan.GetComponent<MapGridComponent>(preserved.Owner);
            atmos.RebuildGridAtmosphere((preserved.Owner, preservedAtmos, preservedMapGrid));
            var mix = TileAir(pair, preserved.Owner, map.MapUid, new Vector2i(0, 0))!;
            mix.Clear();
            mix.AdjustMoles(Gas.Oxygen, 15f);
            mix.AdjustMoles(Gas.Nitrogen, 70f);
            entMan.AddComponent<SectorDeflectorComponent>(preserved.Owner);
            var kept = TileAir(pair, preserved.Owner, map.MapUid, new Vector2i(0, 0))!;
            Assert.Multiple(() =>
            {
                Assert.That(kept.GetMoles(Gas.Oxygen), Is.EqualTo(15f).Within(0.01f), "existing oxygen must not be overwritten");
                Assert.That(kept.GetMoles(Gas.Nitrogen), Is.EqualTo(70f).Within(0.01f), "existing nitrogen must not be overwritten");
            });
            Assert.That(atmos.EnsureBreathableAtmosphere(preserved.Owner), Is.False);

            // A grid with an atmosphere component but vacuum tiles gets filled.
            var vacuum = maps.CreateGridEntity(map.MapId);
            xform.SetWorldPosition(vacuum.Owner, new Vector2(100f, 100f));
            maps.SetTile(vacuum, new Vector2i(0, 0), map.Tile.Tile);
            var vacuumAtmos = entMan.AddComponent<GridAtmosphereComponent>(vacuum.Owner);
            var vacuumMapGrid = entMan.GetComponent<MapGridComponent>(vacuum.Owner);
            atmos.RebuildGridAtmosphere((vacuum.Owner, vacuumAtmos, vacuumMapGrid));
            var vacuumMix = TileAir(pair, vacuum.Owner, map.MapUid, new Vector2i(0, 0))!;
            vacuumMix.Clear();
            Assert.That(atmos.EnsureBreathableAtmosphere(vacuum.Owner), Is.True, "vacuum grid must be filled");
            Assert.That(TileAir(pair, vacuum.Owner, map.MapUid, new Vector2i(0, 0))!.GetMoles(Gas.Oxygen),
                Is.GreaterThan(Atmospherics.OxygenMolesStandard * 0.5f));
            entMan.AddComponent<SectorDeflectorComponent>(vacuum.Owner);
            Assert.That(TileAir(pair, vacuum.Owner, map.MapUid, new Vector2i(0, 0))!.GetMoles(Gas.Oxygen),
                Is.EqualTo(Atmospherics.OxygenMolesStandard).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }
}
