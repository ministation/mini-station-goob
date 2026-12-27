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
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var serverEntMan = server.EntMan;
        var clientEntMan = client.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var meta = server.System<MetaDataSystem>();
        var loader = server.System<MapLoaderSystem>();
        EntityUid loadedGrid = default;
        EntityUid runtimeGrid = default;
        EntityUid namedGrid = default;
        NetEntity loadedNet = default;
        NetEntity runtimeNet = default;
        NetEntity namedNet = default;

        await server.WaitPost(() =>
        {
            maps.CreateMap(out var mapId);
            Assert.That(loader.TryLoadGrid(mapId, new ResPath("/Maps/Salvage/small-chef.yml"), out var loaded),
                Is.True, "the salvage map with the default grid name must load");
            loadedGrid = loaded!.Value.Owner;
            loadedNet = serverEntMan.GetNetEntity(loadedGrid);

            // Grids created at runtime never receive MapInitEvent.
            runtimeGrid = maps.CreateGridEntity(mapId).Owner;
            runtimeNet = serverEntMan.GetNetEntity(runtimeGrid);

            // An explicit name set after creation must survive.
            namedGrid = maps.CreateGridEntity(mapId).Owner;
            meta.SetEntityName(namedGrid, "Station");
            namedNet = serverEntMan.GetNetEntity(namedGrid);
        });

        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            var expected = Loc.GetString("grid-default-name");
            Assert.Multiple(() =>
            {
                Assert.That(expected, Is.Not.EqualTo("grid"),
                    "the localized grid name must differ from the engine default");
                Assert.That(serverEntMan.GetComponent<MetaDataComponent>(loadedGrid).EntityName, Is.EqualTo(expected),
                    "a loaded grid named 'grid' must receive the localized name");
                Assert.That(serverEntMan.GetComponent<MetaDataComponent>(runtimeGrid).EntityName, Is.EqualTo(expected),
                    "a runtime grid named 'grid' must receive the localized name");
                Assert.That(serverEntMan.GetComponent<MetaDataComponent>(namedGrid).EntityName, Is.EqualTo("Station"),
                    "an explicitly named grid must keep its name");
            });
        });

        await client.WaitAssertion(() =>
        {
            var expected = Loc.GetString("grid-default-name");
            Assert.Multiple(() =>
            {
                Assert.That(clientEntMan.GetComponent<MetaDataComponent>(clientEntMan.GetEntity(loadedNet)).EntityName,
                    Is.EqualTo(expected), "the client must see the localized loaded grid name");
                Assert.That(clientEntMan.GetComponent<MetaDataComponent>(clientEntMan.GetEntity(runtimeNet)).EntityName,
                    Is.EqualTo(expected), "the client must see the localized runtime grid name");
                Assert.That(clientEntMan.GetComponent<MetaDataComponent>(clientEntMan.GetEntity(namedNet)).EntityName,
                    Is.EqualTo("Station"), "the client must see the explicit grid name");
            });
        });

        await pair.CleanReturnAsync();
    }
}
