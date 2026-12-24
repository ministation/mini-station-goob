// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server.Body.Systems;
using Content.Server.Medical;
using Content.Server.Medical.Components;
using Content.Server.Store.Components;
using Content.Shared._ES.Interaction.ForcedFacing;
using Content.Shared._Lavaland.Shuttles.Components;
using Content.Shared.DoAfter;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Serilog.Events;

namespace Content.IntegrationTests.Tests.Serialization;

/// <summary>
/// A ship or grid save excludes entities that are not savable or were explicitly excluded (crew at round end).
/// Components that keep entity references used to write those skipped references as "invalid", and loading
/// the saved map then logged
/// "entity_deserializer: Encountered invalid EntityUid reference while reading entity ..., component: ...".
/// </summary>
[TestFixture]
public sealed partial class InvalidEntityReferenceSerializationTest
{
    private const string SavableActorId = "SavableForcedFacingActorSaveTestDummy";
    private const string SavableStoreId = "SavableStoreRefundStoreSaveTestDummy";
    private const string SavableScanTargetId = "SavableHealthAnalyzerTargetSaveTestDummy";
    private const string SavableDockingShuttleId = "SavableDockingShuttleSaveTestDummy";
    private const string DockingConsoleId = "DockingConsoleSaveTestDummy";
    private const string DockingConsoleShuttleTag = "DockingConsoleSaveTestShuttle";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: Tag
  id: {DockingConsoleShuttleTag}

- type: entity
  id: {SavableActorId}
  components:
  - type: Transform

- type: entity
  id: {SavableStoreId}
  components:
  - type: Transform

- type: entity
  id: {SavableScanTargetId}
  components:
  - type: Transform

- type: entity
  id: {SavableDockingShuttleId}
  components:
  - type: Transform
  - type: MiningShuttle
  - type: DockingShuttle
  - type: Tag
    tags:
    - {DockingConsoleShuttleTag}

- type: entity
  id: {DockingConsoleId}
  components:
  - type: Transform
  - type: DockingConsole
    windowTitle: mining-console-window-title
    shuttleWhitelist:
      tags:
      - {DockingConsoleShuttleTag}
";

    [Test]
    public async Task ForcedFacingSerializationDropsNonSavableActor()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var doAfter = entMan.System<SharedDoAfterSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid mob = default;
        EntityUid mobTarget = default;
        EntityUid savableActor = default;
        EntityUid savableTarget = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
                mobTarget = entMan.SpawnEntity("ReinforcedPlasmaWindow", map.GridCoords);
                savableActor = entMan.SpawnEntity(SavableActorId, map.GridCoords);
                savableTarget = entMan.SpawnEntity("ReinforcedPlasmaWindow", map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(mob).EntityPrototype?.MapSavable, Is.False,
                    "player mobs are expected to be non-savable, otherwise this test would not reproduce the error");
                Assert.That(entMan.GetComponent<MetaDataComponent>(savableActor).EntityPrototype?.MapSavable, Is.True);

                Assert.That(StartFaceDoAfter(entMan, doAfter, mob, mobTarget), Is.True, "failed to start the mob's do-after");
                LinkFacing(entMan, savableActor, savableTarget);

                Assert.That(entMan.GetComponent<ESForcedFacingTargetComponent>(mobTarget).Facing, Does.Contain(mob));
                Assert.That(entMan.GetComponent<ESForcedFacingTargetComponent>(savableTarget).Facing, Does.Contain(savableActor));

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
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
        Assert.That(yaml, Does.Contain("type: ESForcedFacingTarget"),
            "the savable facing relation must still be written to the save");

        await server.WaitAssertion(() =>
        {
            if (entMan.TryGetComponent<ESForcedFacingTargetComponent>(mobTarget, out var mobTargetComp))
                Assert.That(mobTargetComp.Facing, Is.Empty, "the non-savable actor was removed from the target's facing set");

            if (entMan.TryGetComponent<ESForcedFacingComponent>(mob, out var mobFacing))
                Assert.That(mobFacing.Targets, Is.Empty, "the non-savable actor lost its forced facing target");

            Assert.That(entMan.GetComponent<ESForcedFacingTargetComponent>(savableTarget).Facing,
                Does.Contain(savableActor), "a savable facing relation must not be pruned");
            Assert.That(entMan.GetComponent<ESForcedFacingComponent>(savableActor).Targets,
                Does.Contain(savableTarget), "a savable facing relation must not be pruned");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StoreRefundSerializationDropsUnsavedStore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        StoreRefundComponent savedItemComp = default!;
        StoreRefundComponent unsavedItemComp = default!;
        EntityUid savedStore = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                // A store on the saved grid stays in the save.
                savedStore = entMan.SpawnEntity(SavableStoreId, map.GridCoords);
                var savedItem = entMan.SpawnEntity("Crowbar", map.GridCoords);
                savedItemComp = entMan.EnsureComponent<StoreRefundComponent>(savedItem);
                SetStoreEntity(savedItemComp, savedStore);

                // A store on another map is outside the saved grid.
                entMan.System<SharedMapSystem>().CreateMap(out var otherMapId);
                var unsavedStore = entMan.SpawnEntity(SavableStoreId, new MapCoordinates(Vector2.Zero, otherMapId));
                var unsavedItem = entMan.SpawnEntity("Crowbar", map.GridCoords);
                unsavedItemComp = entMan.EnsureComponent<StoreRefundComponent>(unsavedItem);
                SetStoreEntity(unsavedItemComp, unsavedStore);

                Assert.That(entMan.GetComponent<MetaDataComponent>(unsavedStore).EntityPrototype?.MapSavable, Is.True,
                    "the unsaved store must be savable to test the grid boundary, not a non-savable prototype");

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = GetReferenceErrors(errors);
        Assert.That(referenceErrors, Is.Empty, string.Join('\n', referenceErrors));
        Assert.That(yaml, Does.Not.Contain("storeEntity: invalid"), "the saved grid must not contain an invalid store reference");
        Assert.That(yaml, Does.Not.Contain("- invalid"), "the saved grid must not contain invalid entity references");
        Assert.That(yaml, Does.Contain("type: StoreRefund"), "the refund component must still be written to the save");

        await server.WaitAssertion(() =>
        {
            Assert.That(savedItemComp.StoreEntity, Is.EqualTo(savedStore),
                "a store that is part of the save must stay referenced");
            Assert.That(unsavedItemComp.StoreEntity, Is.Null,
                "a store outside the saved grid must not be serialized");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HealthAnalyzerSerializationDropsNonSavableScanTarget()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid unsavedAnalyzer = default;
        EntityUid savableAnalyzer = default;
        EntityUid mob = default;
        EntityUid savableTarget = default;
        EntityUid bodyPart = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                unsavedAnalyzer = entMan.SpawnEntity("HandheldHealthAnalyzer", map.GridCoords);
                savableAnalyzer = entMan.SpawnEntity("HandheldHealthAnalyzer", map.GridCoords);
                mob = entMan.SpawnEntity("MobHuman", map.GridCoords);
                savableTarget = entMan.SpawnEntity(SavableScanTargetId, map.GridCoords);

                Assert.That(entMan.GetComponent<MetaDataComponent>(mob).EntityPrototype?.MapSavable, Is.False,
                    "player mobs are expected to be non-savable, otherwise this test would not reproduce the error");
            });

            // Let the mob's body parts initialize before linking one to the analyzer.
            await server.WaitRunTicks(1);

            await server.WaitAssertion(() =>
            {
                var bodySystem = entMan.System<BodySystem>();
                bodyPart = bodySystem.GetBodyChildren(mob).First().Id;

                var analyzerSystem = entMan.System<HealthAnalyzerSystem>();
                var unsavedComp = entMan.GetComponent<HealthAnalyzerComponent>(unsavedAnalyzer);
                analyzerSystem.BeginAnalyzingEntity((unsavedAnalyzer, unsavedComp), mob, bodyPart);
                Assert.That(unsavedComp.ScannedEntity, Is.EqualTo(mob));
                Assert.That(unsavedComp.CurrentBodyPart, Is.EqualTo(bodyPart));

                var savableComp = entMan.GetComponent<HealthAnalyzerComponent>(savableAnalyzer);
                analyzerSystem.BeginAnalyzingEntity((savableAnalyzer, savableComp), savableTarget);
                Assert.That(savableComp.ScannedEntity, Is.EqualTo(savableTarget));

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var referenceErrors = GetReferenceErrors(errors);
        Assert.That(referenceErrors, Is.Empty, string.Join('\n', referenceErrors));
        Assert.That(yaml, Does.Not.Contain("scannedEntity: invalid"),
            "the saved grid must not contain an invalid scanned entity reference");
        Assert.That(yaml, Does.Not.Contain("currentBodyPart: invalid"),
            "the saved grid must not contain an invalid body part reference");
        Assert.That(yaml, Does.Not.Contain("- invalid"), "the saved grid must not contain invalid entity references");
        Assert.That(yaml, Does.Contain("type: HealthAnalyzer"), "the analyzer component must still be written to the save");

        await server.WaitAssertion(() =>
        {
            var unsavedComp = entMan.GetComponent<HealthAnalyzerComponent>(unsavedAnalyzer);
            Assert.That(unsavedComp.ScannedEntity, Is.Null,
                "the non-savable scan target must not stay referenced");
            Assert.That(unsavedComp.CurrentBodyPart, Is.Null,
                "the non-savable scan body part must not stay referenced");

            var savableComp = entMan.GetComponent<HealthAnalyzerComponent>(savableAnalyzer);
            Assert.That(savableComp.ScannedEntity, Is.EqualTo(savableTarget),
                "a scan target that is part of the save must stay referenced");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DockingConsoleSerializationDropsUnsavedShuttle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var mapSystem = entMan.System<SharedMapSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var saveErrors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(saveErrors);

        EntityUid console = default;
        EntityUid shuttle = default;
        MapId shuttleMapId = default;
        MapId loadedMapId = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                // The shuttle is on another map, so it is not part of the saved grid.
                mapSystem.CreateMap(out shuttleMapId);
                shuttle = entMan.SpawnEntity(SavableDockingShuttleId, new MapCoordinates(Vector2.Zero, shuttleMapId));

                console = entMan.SpawnEntity(DockingConsoleId, map.GridCoords);
                var consoleComp = entMan.GetComponent<DockingConsoleComponent>(console);
                Assert.That(consoleComp.Shuttle, Is.EqualTo(shuttle),
                    "the console must reference the shuttle to reproduce the dangling reference");
                Assert.That(consoleComp.HasShuttle, Is.True);

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer,
                    new SerializationOptions { MissingEntityBehaviour = MissingEntityBehaviour.Ignore }),
                    Is.True, "failed to save the grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(saveErrors);
        }

        Assert.That(GetReferenceErrors(saveErrors), Is.Empty, string.Join('\n', GetReferenceErrors(saveErrors)));
        Assert.That(yaml, Does.Contain(DockingConsoleId), "the console entity must be part of the save");
        Assert.That(yaml, Does.Not.Contain("shuttle: invalid"), "the saved grid must not contain an invalid shuttle reference");
        Assert.That(yaml, Does.Not.Contain("- invalid"), "the saved grid must not contain invalid entity references");

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<DockingConsoleComponent>(console);
            Assert.That(consoleComp.Shuttle, Is.Null, "the unsaved shuttle reference must be cleared before serialization");
            Assert.That(consoleComp.HasShuttle, Is.False, "a console without a saved shuttle must not claim to have one");
        });

        // Loading the saved grid reproduces the production error signature if the dangling reference is written.
        var loadErrors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(loadErrors);
        try
        {
            await server.WaitAssertion(() =>
            {
                using var reader = new StringReader(yaml);
                Assert.That(mapLoader.TryLoadGrid(reader, "docking-console-save-test.yml", out var loadedMap, out _),
                    Is.True, "the saved grid must load back");
                loadedMapId = loadedMap!.Value.Comp.MapId;
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(loadErrors);
        }

        var invalidReferences = loadErrors.Snapshot()
            .Where(message => message.Contains("Encountered invalid EntityUid reference"))
            .ToArray();
        Assert.That(invalidReferences, Is.Empty, string.Join('\n', invalidReferences));

        // The test map is cleaned up by the pair, but these two maps were created by the test itself.
        await server.WaitAssertion(() =>
        {
            if (mapSystem.MapExists(loadedMapId))
                mapSystem.DeleteMap(loadedMapId);
            if (mapSystem.MapExists(shuttleMapId))
                mapSystem.DeleteMap(shuttleMapId);

            Assert.That(mapSystem.MapExists(loadedMapId), Is.False, "the loaded map must be removed before returning the pair");
            Assert.That(mapSystem.MapExists(shuttleMapId), Is.False, "the shuttle map must be removed before returning the pair");
            Assert.That(entMan.Deleted(shuttle), Is.True, "the shuttle must be removed before returning the pair");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DockingConsoleSerializationKeepsSavedShuttle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = entMan.System<MapLoaderSystem>();
        var logMan = server.ResolveDependency<ILogManager>();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);

        EntityUid console = default;
        EntityUid shuttle = default;
        var yaml = string.Empty;

        try
        {
            await server.WaitAssertion(() =>
            {
                shuttle = entMan.SpawnEntity(SavableDockingShuttleId, map.GridCoords);
                console = entMan.SpawnEntity(DockingConsoleId, map.GridCoords);

                var consoleComp = entMan.GetComponent<DockingConsoleComponent>(console);
                Assert.That(consoleComp.Shuttle, Is.EqualTo(shuttle),
                    "the console must reference the shuttle to reproduce the saved reference");

                using var writer = new StringWriter();
                Assert.That(mapLoader.TrySaveGrid(map.Grid.Owner, writer), Is.True, "failed to save the grid");
                yaml = writer.ToString();
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        Assert.That(GetReferenceErrors(errors), Is.Empty, string.Join('\n', GetReferenceErrors(errors)));
        Assert.That(yaml, Does.Match(@"shuttle: \d+"),
            "a shuttle that is part of the save must stay referenced in the saved grid");
        Assert.That(yaml, Does.Not.Contain("shuttle: invalid"));

        await server.WaitAssertion(() =>
        {
            var consoleComp = entMan.GetComponent<DockingConsoleComponent>(console);
            Assert.That(consoleComp.Shuttle, Is.EqualTo(shuttle), "savable shuttles must not be pruned");
            Assert.That(consoleComp.HasShuttle, Is.True);
        });

        await pair.CleanReturnAsync();
    }

    private static bool StartFaceDoAfter(IEntityManager entMan, SharedDoAfterSystem doAfter, EntityUid user, EntityUid target)
    {
        var args = new DoAfterArgs(entMan, user, TimeSpan.FromSeconds(10), new TestDoAfterEvent(), null, target: target)
        {
            Broadcast = true,
            BreakOnMove = false,
            RequireCanInteract = false,
            DistanceThreshold = null,
        };
        return doAfter.TryStartDoAfter(args);
    }

    private static void SetStoreEntity(StoreRefundComponent comp, EntityUid store)
    {
        typeof(StoreRefundComponent).GetField(nameof(StoreRefundComponent.StoreEntity))!.SetValue(comp, (EntityUid?) store);
    }

    // ESForcedFacing components restrict writes to ESForcedFacingSystem; set up a savable pair directly.
    private static void LinkFacing(IEntityManager entMan, EntityUid actor, EntityUid target)
    {
        var actorComp = entMan.EnsureComponent<ESForcedFacingComponent>(actor);
        var targetComp = entMan.EnsureComponent<ESForcedFacingTargetComponent>(target);
        typeof(ESForcedFacingComponent).GetField(nameof(ESForcedFacingComponent.Targets))!
            .SetValue(actorComp, new List<EntityUid> { target });
        typeof(ESForcedFacingTargetComponent).GetField(nameof(ESForcedFacingTargetComponent.Facing))!
            .SetValue(targetComp, new HashSet<EntityUid> { actor });
    }

    private static string[] GetReferenceErrors(ErrorLogCapture errors)
    {
        return errors.Snapshot()
            .Where(message =>
                message.Contains("Encountered a reference to a missing entity")
                || message.Contains("Encountered a reference to a deleted entity")
                || message.Contains("Encountered an invalid entityUid reference"))
            .ToArray();
    }

    [Serializable, NetSerializable]
    private sealed partial class TestDoAfterEvent : DoAfterEvent
    {
        public override DoAfterEvent Clone()
        {
            return this;
        }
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
