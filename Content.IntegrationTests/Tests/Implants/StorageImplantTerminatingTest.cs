// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Implants;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Implants;

/// <summary>
/// Deleting a storage implant while it is still implanted raises <see cref="Content.Shared.Implants.ImplantRemovedEvent"/>,
/// and <see cref="StorageImplantSystem"/> used to eject the implant's contents there. By that point the implant and
/// everything inside it are already terminating, so the ejection only detached terminating entities and the engine
/// reported "system.transform: Attempting to detach a terminating entity: ...".
/// </summary>
[TestFixture]
[TestOf(typeof(StorageImplantSystem))]
public sealed class StorageImplantTerminatingTest
{
    [Test]
    public async Task DeletingImplantDoesNotEjectTerminatingContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        EntityUid implant = default;
        EntityUid item = default;

        await server.WaitPost(() =>
        {
            var subdermal = server.System<SubdermalImplantSystem>();
            var storage = server.System<SharedStorageSystem>();

            mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
            implant = entMan.SpawnEntity("StorageImplant", map.GridCoords);
            subdermal.ForceImplant(mob, implant);
            Assert.That(entMan.GetComponent<SubdermalImplantComponent>(implant).ImplantedEntity,
                Is.EqualTo(mob), "the storage implant must be implanted into the mob");

            item = entMan.SpawnEntity("Crowbar", map.GridCoords);
            Assert.That(storage.Insert(implant, item, out _), Is.True,
                "the crowbar must be stored in the storage implant");
        });

        // Deleting the implant flags it and its contents as terminating, then detaches it from the mob, which raises
        // the implant removal event. Without the guard the contents are dropped there and the engine logs the error.
        await server.WaitPost(() => entMan.DeleteEntity(implant));

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(implant), Is.True);
            Assert.That(entMan.Deleted(item), Is.True, "contents are deleted together with the implant");
            Assert.That(entMan.Deleted(mob), Is.False, "only the implant is deleted");
        });

        // The engine error would also be reported by the pooled server log here.
        await pair.CleanReturnAsync();
    }
}
