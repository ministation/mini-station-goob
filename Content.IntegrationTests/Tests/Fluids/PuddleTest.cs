// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Client.IconSmoothing;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Coordinates;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Fluids
{
    [TestFixture]
    [TestOf(typeof(PuddleComponent))]
    public sealed class PuddleTest
    {
        [Test]
        public async Task TilePuddleTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var testMap = await pair.CreateTestMap();

            var spillSystem = server.System<PuddleSystem>();

            await server.WaitAssertion(() =>
            {
                var solution = new Solution("Water", FixedPoint2.New(20));
                var tile = testMap.Tile;
                var gridUid = tile.GridUid;
                var (x, y) = tile.GridIndices;
                var coordinates = new EntityCoordinates(gridUid, x, y);

                Assert.That(spillSystem.TrySpillAt(coordinates, solution, out _), Is.True);
            });
            await pair.RunTicksSync(5);

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task SpaceNoPuddleTest()
        {
            await using var pair = await PoolManager.GetServerClient();
            var server = pair.Server;

            var testMap = await pair.CreateTestMap();
            var grid = testMap.Grid;

            var spillSystem = server.System<PuddleSystem>();
            var mapSystem = server.System<SharedMapSystem>();

            // Remove all tiles (collect first — mutating during GetAllTiles can empty chunks mid-enum).
            await server.WaitPost(() =>
            {
                var tiles = new List<(Vector2i GridIndices, Tile Tile)>();
                foreach (var tile in mapSystem.GetAllTiles(grid.Owner, grid.Comp))
                {
                    tiles.Add((tile.GridIndices, Tile.Empty));
                }

                mapSystem.SetTiles(grid, tiles);
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                var coordinates = grid.Owner.ToCoordinates();
                var solution = new Solution("Water", FixedPoint2.New(20));

                Assert.That(spillSystem.TrySpillAt(coordinates, solution, out _), Is.False);
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task PuddlePrototypesHaveIconSmooth()
        {
            await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
            var client = pair.Client;
            var protoMan = client.ResolveDependency<IPrototypeManager>();
            var componentFactory = client.ResolveDependency<IComponentFactory>();

            await client.WaitAssertion(() =>
            {
                string[] ids =
                {
                    "Puddle",
                    "PuddleSmear",
                    "PuddleVomit",
                    "PuddleBloodSmall",
                    "PuddleBlood",
                    "PuddleSpaceLube",
                    "PuddleWatermelon",
                };

                Assert.Multiple(() =>
                {
                    foreach (var id in ids)
                    {
                        var proto = protoMan.Index<EntityPrototype>(id);
                        var hasSmooth = proto.TryGetComponent<IconSmoothComponent>(out var smooth, componentFactory);
                        Assert.That(hasSmooth, Is.True, $"{id} should have IconSmoothComponent.");
                        if (!hasSmooth)
                            continue;

                        Assert.That(smooth.SmoothKey, Is.EqualTo("puddles"), $"{id} IconSmooth key.");
                        Assert.That(smooth.StateBase, Is.EqualTo("splat"), $"{id} IconSmooth base.");
                        Assert.That(smooth.Mode, Is.EqualTo(IconSmoothingMode.CardinalFlags), $"{id} IconSmooth mode.");
                        Assert.That(smooth.AdditionalKeys, Does.Contain("walls"), $"{id} IconSmooth additionalKeys.");
                    }
                });
            });

            await pair.CleanReturnAsync();
        }

        [Test]
        public async Task AdjacentLargePuddlesSmoothTogether()
        {
            await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
            var server = pair.Server;
            var client = pair.Client;
            var testMap = await pair.CreateTestMap();

            var serverEntMan = server.EntMan;
            var mapSystem = server.System<SharedMapSystem>();
            var puddleSystem = server.System<PuddleSystem>();

            var grid = testMap.Grid;
            var origin = testMap.Tile.GridIndices;
            var floor = testMap.Tile.Tile;
            var tileA = origin;
            var tileB = origin + new Vector2i(1, 0);
            var tileSmall = origin + new Vector2i(0, 1);
            var tileWall = origin + new Vector2i(1, 1);
            var tileMedium = origin + new Vector2i(2, 0);

            NetEntity netA = default;
            NetEntity netB = default;
            NetEntity netSmall = default;
            NetEntity netMedium = default;

            await server.WaitPost(() =>
            {
                // The default test map is a single tile; extend it so the puddles have neighbours.
                foreach (var tile in new[] { tileB, tileSmall, tileWall, tileMedium })
                    mapSystem.SetTile(grid, tile, floor);

                serverEntMan.SpawnEntity("WallSolid", mapSystem.GridTileToLocal(grid, grid.Comp, tileWall));
            });

            await pair.RunTicksSync(5);

            await server.WaitAssertion(() =>
            {
                var largeSolutionA = new Solution("Water", FixedPoint2.New(40));
                var largeSolutionB = new Solution("Water", FixedPoint2.New(40));
                var smallSolution = new Solution("Water", FixedPoint2.New(5));
                var mediumSolution = new Solution("Water", FixedPoint2.New(20));

                Assert.That(puddleSystem.TrySpillAt(mapSystem.GridTileToLocal(grid, grid.Comp, tileA), largeSolutionA, out var puddleA, sound: false), Is.True);
                Assert.That(puddleSystem.TrySpillAt(mapSystem.GridTileToLocal(grid, grid.Comp, tileB), largeSolutionB, out var puddleB, sound: false), Is.True);
                Assert.That(puddleSystem.TrySpillAt(mapSystem.GridTileToLocal(grid, grid.Comp, tileSmall), smallSolution, out var puddleSmall, sound: false), Is.True);
                Assert.That(puddleSystem.TrySpillAt(mapSystem.GridTileToLocal(grid, grid.Comp, tileMedium), mediumSolution, out var puddleMedium, sound: false), Is.True);

                netA = serverEntMan.GetNetEntity(puddleA);
                netB = serverEntMan.GetNetEntity(puddleB);
                netSmall = serverEntMan.GetNetEntity(puddleSmall);
                netMedium = serverEntMan.GetNetEntity(puddleMedium);
            });

            await pair.RunTicksSync(10);

            await client.WaitAssertion(() =>
            {
                var spriteSys = client.System<SpriteSystem>();
                var entMan = client.EntMan;

                Assert.Multiple(() =>
                {
                    // Large A connects only to large B to the east; the small puddle to the north is ignored.
                    AssertPuddleState(entMan, spriteSys, netA, true, "splat4", "large puddle A");
                    // Large B connects to large A to the west and to the wall to the north (additionalKeys: walls).
                    AssertPuddleState(entMan, spriteSys, netB, true, "splat9", "large puddle B");
                    // Small puddles do not smooth.
                    AssertPuddleState(entMan, spriteSys, netSmall, false, "splata", "small puddle");
                    // Medium puddles do not smooth either.
                    AssertPuddleState(entMan, spriteSys, netMedium, false, "splatb", "medium puddle");
                });
            });

            await pair.CleanReturnAsync();
        }

        private static void AssertPuddleState(
            IEntityManager entMan,
            SpriteSystem spriteSys,
            NetEntity netUid,
            bool enabled,
            string expectedState,
            string label)
        {
            var found = entMan.TryGetEntity(netUid, out var uid);
            Assert.That(found, Is.True, $"Client did not receive {label}.");
            if (!found || uid is not { } owner)
                return;

            var hasSmooth = entMan.TryGetComponent<IconSmoothComponent>(owner, out var smooth);
            Assert.That(hasSmooth, Is.True, $"{label} should have IconSmoothComponent.");
            if (!hasSmooth)
                return;

            Assert.That(smooth.Enabled, Is.EqualTo(enabled), $"{label} IconSmooth enabled.");

            var hasSprite = entMan.TryGetComponent<SpriteComponent>(owner, out var sprite);
            Assert.That(hasSprite, Is.True, $"{label} should have SpriteComponent.");
            if (!hasSprite)
                return;

            var hasLayer = spriteSys.TryGetLayer((owner, sprite), 0, out _, false);
            Assert.That(hasLayer, Is.True, $"{label} should have a base sprite layer.");
            if (!hasLayer)
                return;

            Assert.That(spriteSys.LayerGetRsiState((owner, sprite), 0).Name, Is.EqualTo(expectedState), $"{label} sprite state.");
        }
    }
}
