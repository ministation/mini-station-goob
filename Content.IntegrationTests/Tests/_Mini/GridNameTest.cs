// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.IntegrationTests.Pair;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Engine grids default to the name "grid"; Mini shows a localized name instead.
/// </summary>
[TestFixture]
public sealed class GridNameTest
{
    [Test]
    public async Task DefaultGridNameIsLocalized()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var loader = server.System<MapLoaderSystem>();
        EntityUid grid = default;

        await server.WaitPost(() =>
        {
            maps.CreateMap(out var mapId);
            Assert.That(loader.TryLoadGrid(mapId, new ResPath("/Maps/Salvage/small-chef.yml"), out var loaded),
                Is.True, "the salvage map with the default grid name must load");
            grid = loaded!.Value.Owner;
        });

        await server.WaitAssertion(() =>
        {
            var expected = Loc.GetString("grid-default-name");
            Assert.Multiple(() =>
            {
                Assert.That(expected, Is.Not.EqualTo("grid"),
                    "the localized grid name must differ from the engine default");
                Assert.That(entMan.GetComponent<MetaDataComponent>(grid).EntityName, Is.EqualTo(expected),
                    "a loaded grid named 'grid' must receive the localized name");
            });
        });

        await pair.CleanReturnAsync();
    }
}
