// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Roles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class GuildMasterAccessTest
{
    [Test]
    public async Task GuildMasterHasFullOutpostAccess()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var loader = server.System<MapLoaderSystem>();
            maps.CreateMap(out var mapId);
            Assert.That(loader.TryLoadGrid(mapId, new ResPath("/Maps/_NF/POI/trademall.yml"), out var loaded), Is.True);
            var grid = loaded!.Value.Owner;
            var mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new Vector2(0.5f, 0.5f)));
            entMan.EnsureComponent<AccessComponent>(mob);
            server.System<SharedAccessSystem>().SetAccessToJob(mob, server.ProtoMan.Index<JobPrototype>("AdventurerGuildMaster"), extended: false);
            var access = server.System<AccessReaderSystem>();
            var denied = new List<string>();
            var query = entMan.EntityQueryEnumerator<AccessReaderComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out var reader, out var xform))
            {
                if (xform.GridUid != grid)
                    continue;
                if (!access.IsAllowed(mob, uid))
                {
                    var proto = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
                    denied.Add($"{proto} ({uid})");
                }
            }
            Assert.That(denied, Is.Empty, "Guild master must have full access to the outpost: " + string.Join(", ", denied));
        });
        await pair.CleanReturnAsync();
    }
}
