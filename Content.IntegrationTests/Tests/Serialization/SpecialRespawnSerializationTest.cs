// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Shared.Respawn;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Serialization;

/// <summary>
/// Saving a grid truncates its parent map entity. NukeDisk caches a StationMap pair (map, grid)
/// in SpecialRespawnComponent, so a disk on a saved ship grid logged
/// "entity_serializer: ... NukeDisk:SpecialRespawn is attempting to serialize references to a truncated entity ..."
/// and wrote invalid entity references.
/// </summary>
[TestFixture]
public sealed class SpecialRespawnSerializationTest
{
    [Test]
    public async Task SpecialRespawnSerializationDropsUnsavedStationReferences()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var mapSystem = entMan.System<SharedMapSystem>();
        var transform = entMan.System<SharedTransformSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid stationDisk = default;
        EntityUid movedDisk = default;
        EntityUid shipDisk = default;
        EntityUid ship = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                stationDisk = entMan.SpawnEntity("NukeDisk", map.GridCoords);
                movedDisk = entMan.SpawnEntity("NukeDisk", map.GridCoords);
            });

            // Let ComponentStartup queue and run SpecialRespawnSetupEvent so StationMap is set.
            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                // Production case: the disk spawned on the station grid and was then moved onto a ship grid,
                // so both cached StationMap references point outside the saved grid.
                var shipEntity = mapSystem.CreateGridEntity(map.MapId);
                ship = shipEntity.Owner;
                mapSystem.SetTile(shipEntity, shipEntity, Vector2i.Zero, new Tile(1));
                transform.SetParent(movedDisk, ship);
                shipDisk = entMan.SpawnEntity("NukeDisk", new EntityCoordinates(ship, 0.5f, 0.5f));

                var movedComp = entMan.GetComponent<SpecialRespawnComponent>(movedDisk);
                Assert.That(movedComp.StationMap.Item1, Is.EqualTo(map.MapUid),
                    "the moved disk must still cache the station map before saving");
                Assert.That(movedComp.StationMap.Item2, Is.EqualTo(map.Grid.Owner),
                    "the moved disk must still cache the station grid before saving");
            });

            // Let the disk spawned on the ship record the ship's map and grid.
            await server.WaitRunTicks(2);

            await server.WaitAssertion(() =>
            {
                var shipComp = entMan.GetComponent<SpecialRespawnComponent>(shipDisk);
                Assert.That(shipComp.StationMap.Item1, Is.EqualTo(map.MapUid),
                    "the ship disk must reference the map before saving");
                Assert.That(shipComp.StationMap.Item2, Is.EqualTo(ship),
                    "the ship disk must reference the saved grid before saving");

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(ship, writer), Is.True, "failed to save the ship grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = GetReferenceErrors(errors);
        Assert.That(referenceErrors, Is.Empty, string.Join('\n', referenceErrors));
        Assert.That(yaml, Does.Not.Contain("- invalid"), "the saved grid must not contain invalid entity references");
        Assert.That(yaml, Does.Contain("type: SpecialRespawn"),
            "the respawn component of a disk on the saved grid must still be written to the save");

        await server.WaitAssertion(() =>
        {
            var stationComp = entMan.GetComponent<SpecialRespawnComponent>(stationDisk);
            Assert.That(stationComp.StationMap.Item1, Is.EqualTo(map.MapUid),
                "a disk outside the saved grid must keep its station map reference");
            Assert.That(stationComp.StationMap.Item2, Is.EqualTo(map.Grid.Owner),
                "a disk outside the saved grid must keep its station grid reference");

            var movedComp = entMan.GetComponent<SpecialRespawnComponent>(movedDisk);
            Assert.That(movedComp.StationMap.Item1, Is.Null,
                "the station map outside the saved grid must not stay referenced by the moved disk");
            Assert.That(movedComp.StationMap.Item2, Is.Null,
                "the station grid outside the saved grid must not stay referenced by the moved disk");

            var shipComp = entMan.GetComponent<SpecialRespawnComponent>(shipDisk);
            Assert.That(shipComp.StationMap.Item1, Is.Null,
                "the map entity outside the saved grid must not stay referenced");
            Assert.That(shipComp.StationMap.Item2, Is.EqualTo(ship),
                "the saved ship grid must stay referenced");
        });

        await pair.CleanReturnAsync();
    }

    private static string[] GetReferenceErrors(ErrorLogCapture errors)
    {
        return errors.Snapshot()
            .Where(message =>
                message.Contains("Encountered a reference to a missing entity")
                || message.Contains("Encountered a reference to a deleted entity")
                || message.Contains("Encountered an invalid entityUid reference")
                || message.Contains("is attempting to serialize references to a truncated entity"))
            .ToArray();
    }

    private sealed class ErrorLogCapture : ILogHandler
    {
        private readonly List<string> _messages = new();

        public void Log(string sawmillName, LogEvent message)
        {
            if (message.Level < LogEventLevel.Error)
                return;

            lock (_messages)
                _messages.Add(message.RenderMessage());
        }

        public string[] Snapshot()
        {
            lock (_messages)
                return _messages.ToArray();
        }
    }
}
