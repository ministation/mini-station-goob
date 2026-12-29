// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Shared.Shuttles.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Shuttle;

[TestFixture]
public sealed class ShipHarpoonMapTest
{
    private const string PirateIrsPath = "/Maps/_Goobstation/Shuttles/pirates_irs.yml";

    private static readonly string[] GridPaths =
    {
        "/Maps/Shuttles/pirate.yml",
        "/Maps/Shuttles/ShuttleEvent/instigator.yml",
        "/Maps/_NF/Shuttles/BlackMarket/barnacle.yml",
        "/Maps/_NF/Shuttles/BlackMarket/bocakillo.yml",
        "/Maps/_NF/Shuttles/BlackMarket/falcon.yml",
        "/Maps/_NF/Shuttles/BlackMarket/menace.yml",
        "/Maps/_NF/Shuttles/BlackMarket/moray.yml",
        "/Maps/_NF/Shuttles/BlackMarket/schooner.yml",
        "/Maps/_NF/Shuttles/BlackMarket/turncoat.yml",
        "/Maps/_CorvaxGoob/Base/Shuttles/corvax_mining.yml",
        "/Maps/_CorvaxGoob/Lavaland/mining.yml",
        "/Maps/_NF/Shuttles/prospector.yml",
        "/Maps/Shuttles/mining.yml",
    };

    [Test]
    public async Task PirateAndMiningShuttlesLoadWithMappedHarpoon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            mapSystem.CreateMap(out var mapId);

            Assert.That(mapLoader.TryLoadMap(new ResPath(PirateIrsPath), out _, out var irsGrids), Is.True, $"Failed to load {PirateIrsPath}");
            AssertHarpoonOnGrids(entMan, PirateIrsPath, irsGrids ?? new HashSet<Entity<MapGridComponent>>());

            foreach (var path in GridPaths)
            {
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, $"Failed to load {path}");
                AssertHarpoonOnGrids(entMan, path, grid is { } g ? new HashSet<Entity<MapGridComponent>> { g } : new HashSet<Entity<MapGridComponent>>());
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertHarpoonOnGrids(IEntityManager entMan, string path, HashSet<Entity<MapGridComponent>> grids)
    {
        var gridUids = new HashSet<EntityUid>();
        foreach (var g in grids)
            gridUids.Add(g.Owner);

        Assert.That(gridUids, Is.Not.Empty, $"{path}: no grids loaded");

        var count = 0;
        var query = entMan.AllEntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!gridUids.Contains(xform.ParentUid))
                continue;

            count++;
            Assert.Multiple(() =>
            {
                Assert.That(xform.Anchored, Is.True, $"{path}: harpoon must be anchored");
                Assert.That(xform.GridUid, Is.EqualTo(xform.ParentUid), $"{path}: harpoon must sit on its ship grid");
            });
        }

        Assert.That(count, Is.EqualTo(1), $"{path}: expected exactly one mapped harpoon on this ship grid");
    }
}
