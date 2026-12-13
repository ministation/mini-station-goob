// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Power;

/// <summary>
/// Reproduces the production lines "system.transform: Caught exception while attempting to detach an entity to
/// nullspace. Entity: солнечная панель (..., SolarPanel). Exception: System.NullReferenceException" and
/// "entity: Failed to delete all children of entity: ..." that were logged together at a round restart.
/// </summary>
/// <remarks>
/// A solar panel can still reference a collection master that was deleted earlier in the same recursive delete.
/// When the panel itself is detached to nullspace, <see cref="PowerMonitoringConsoleSystem"/> updates the master
/// metadata and dereferences the missing metadata component.
/// </remarks>
[TestFixture]
[TestOf(typeof(PowerMonitoringConsoleSystem))]
public sealed class SolarPanelDeletedCollectionMasterTest
{
    private sealed class ErrorLogCapture : ILogHandler
    {
        public readonly List<string> Messages = [];

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (Messages)
                Messages.Add($"{sawmillName}: {message.RenderMessage()}");
        }

        public string[] Snapshot()
        {
            lock (Messages)
                return Messages.ToArray();
        }
    }

    [Test]
    public async Task DetachingPanelWithDeletedCollectionMasterDoesNotThrow()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var logMan = server.ResolveDependency<ILogManager>();
        var map = await pair.CreateTestMap();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        try
        {
            EntityUid panel = default;
            EntityUid deletedMaster = default;

            await server.WaitPost(() =>
            {
                panel = entMan.SpawnEntity("SolarPanel", map.GridCoords);
                Assert.That(entMan.GetComponent<TransformComponent>(panel).Anchored, Is.True,
                    "the solar panel must be anchored on the grid to raise the anchoring event when deleted");

                // A panel that was already deleted, but is still listed as a child of the panel below.
                // Recursive deletion leaves this stale reference behind when the collection master goes first.
                deletedMaster = entMan.SpawnEntity("SolarPanel", map.GridCoords);
                var deletedMasterDevice = entMan.GetComponent<PowerMonitoringDeviceComponent>(deletedMaster);
                entMan.DeleteEntity(deletedMaster);
                Assert.That(entMan.Deleted(deletedMaster), Is.True);

                var panelDevice = entMan.GetComponent<PowerMonitoringDeviceComponent>(panel);

                // Fake the stale collection state that a recursive delete can leave behind.
#pragma warning disable RA0002
                panelDevice.CollectionMaster = panel;
                panelDevice.ChildDevices[deletedMaster] = deletedMasterDevice;
#pragma warning restore RA0002
            });

            // Deleting the panel detaches it to nullspace, which raises the anchoring event and makes the console
            // system update the metadata of the (already deleted) collection master.
            await server.WaitPost(() => entMan.DeleteEntity(panel));

            await server.WaitAssertion(() =>
            {
                Assert.That(entMan.Deleted(panel), Is.True);

                var unexpected = errors.Snapshot();
                Assert.That(unexpected, Is.Empty,
                    $"detaching a solar panel with a deleted collection master must not log errors: {string.Join('\n', unexpected)}");
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        await pair.CleanReturnAsync();
    }
}
