// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Mind;
using Content.Shared.PowerCell;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class StationSecurityBorgTest
{
    [Test]
    public async Task SecurityBorgsStartArmedAndUnoccupied()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entities = server.EntMan;
        var cells = server.System<PowerCellSystem>();
        var minds = server.System<SharedMindSystem>();
        var containers = server.System<SharedContainerSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var id in new[] { "BorgChassisSecurityStation", "BorgChassisTypanSecurityStation" })
            {
                var borg = entities.SpawnAtPosition(id, map.GridCoords);
                Assert.That(cells.HasBattery(borg), Is.True, id);
                Assert.That(minds.TryGetMind(borg, out _, out _), Is.False, id);
                var modules = containers.GetContainer(borg, "borg_module").ContainedEntities;
                Assert.That(modules.Select(uid => entities.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID),
                    Does.Contain("BorgModuleSecurityStandard"), id);
            }
        });

        await pair.CleanReturnAsync();
    }
}
