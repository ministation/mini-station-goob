// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Bed.Cryostorage;
using Content.Server.DeviceLinking.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared.Access.Components;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.DeviceLinking;
using Content.Shared.GameTicking;
using Content.Shared.Mind.Components;
using Content.Shared.Payload.Components;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Trigger.Components;
using Robust.Shared.Containers;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Serilog.Events;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

/// <summary>
/// Round-end ship saves must survive everything players leave on a ship: assembled payloads with a signal
/// trigger, a silo linked to machines on another grid, device links to cryoed players and to items carried by
/// crew, and storage holding non-savable items. Each of those used to abort TrySaveGrid and lose the ship file.
/// </summary>
[TestFixture]
public sealed class ShipyardSaveResilienceTest
{
    private const string SavableCrewId = "SavableCrewSaveResilienceDummy";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {SavableCrewId}
  components:
  - type: Transform
  - type: MindContainer
";

    [Test]
    public async Task ShipWithPayloadSiloCryoAndCrewLinksSavesAndRecalls()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
        var resources = server.ResolveDependency<IResourceManager>();
        var logMan = server.ResolveDependency<ILogManager>();

        EntityUid station = default;
        EntityUid console = default;
        EntityUid actor = default;

        await server.WaitPost(() =>
        {
            var mainGrid = map.Grid;
            mapSystem.SetTile(mainGrid.Owner, mainGrid.Comp, new Vector2i(1, 0), new Tile(tileDef.TileId));
            station = entMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            entMan.EnsureComponent<StationDataComponent>(station);
            stationSystem.AddGridToStation(station, mainGrid.Owner);
            console = entMan.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            actor = entMan.SpawnEntity("MobHuman", new EntityCoordinates(mainGrid.Owner, 0.5f, 0.5f));
            entMan.EnsureComponent<AccessComponent>(actor).Tags.Clear();
        });
        await server.WaitIdleAsync();

        var errors = new ErrorLogCapture();
        logMan.RootSawmill.AddHandler(errors);
        try
        {
            await server.WaitAssertion(() =>
            {
                const string vessel = "Garden";
                const int price = 38000;
                var yard = server.System<ShipyardSystem>();
                var buyer = Guid.NewGuid();
                var credits = 100_000;

                void Pay(int cost, Func<bool> deliver)
                {
                    if (credits < cost)
                        return;
                    credits -= cost;
                    if (!deliver())
                        credits += cost;
                }

                var consoleComp = entMan.GetComponent<ShipyardConsoleComponent>(console);
                void Order(string id, bool recall = false)
                {
                    consoleComp.NextPurchaseTime = TimeSpan.Zero;
                    yard.Order((console, consoleComp), actor, buyer,
                        new ShipyardConsolePurchaseMessage(id, recall) { Actor = actor }, () => true, Pay);
                }

                var metadata = server.System<MetaDataSystem>();
                var containerSys = entMan.System<SharedContainerSystem>();
                var transform = entMan.System<SharedTransformSystem>();
                var deviceLink = entMan.System<DeviceLinkSystem>();
                var cryoSystem = entMan.System<CryostorageSystem>();

                Order(vessel);
                var home = map.Grid.Owner;
                var ship = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
                var shipGrid = entMan.GetComponent<MapGridComponent>(ship);
                var change = mapSystem.GetAllTiles(ship, shipGrid).First().GridIndices;
                var tileCentre = new EntityCoordinates(ship, change.X + 0.5f, change.Y + 0.5f);

                // (a) Modular grenade with a signal trigger that granted components to its case.
                var grenade = entMan.SpawnEntity("ModularGrenade", tileCentre);
                metadata.SetEntityName(grenade, "resilience-grenade");
                var triggerContainer = containerSys.EnsureContainer<Container>(grenade, "payloadTrigger");
                var payloadContainer = containerSys.EnsureContainer<Container>(grenade, "payload");
                var trigger = entMan.SpawnEntity("SignalTrigger", tileCentre);
                metadata.SetEntityName(trigger, "resilience-trigger");
                var payload = entMan.SpawnEntity("ChemicalPayload", tileCentre);
                Assert.That(containerSys.Insert(payload, payloadContainer), Is.True, "Failed to insert payload");
                Assert.That(containerSys.Insert(trigger, triggerContainer), Is.True, "Failed to insert SignalTrigger");
                Assert.That(entMan.HasComponent<TimerTriggerComponent>(grenade), Is.True,
                    "Inserted SignalTrigger must grant its components to the case");
                var payloadTriggerComp = entMan.GetComponent<PayloadTriggerComponent>(trigger);
                Assert.That(payloadTriggerComp.GrantedComponents, Is.Not.Empty,
                    "The trigger must track the component types it granted");
                Assert.That(containerSys.Remove(trigger, triggerContainer), Is.True, "Failed to remove SignalTrigger");
                Assert.That(entMan.HasComponent<TimerTriggerComponent>(grenade), Is.False,
                    "Removing the trigger must take its granted components back");
                Assert.That(containerSys.Insert(trigger, triggerContainer), Is.True, "Failed to re-insert SignalTrigger");
                Assert.That(entMan.HasComponent<TimerTriggerComponent>(grenade), Is.True,
                    "Re-inserting the trigger must grant its components again");

                // (b) Silo linked to two lathes that are outside the saved ship grid.
                var silo = entMan.SpawnEntity("MachineMaterialSiloTypan", tileCentre);
                metadata.SetEntityName(silo, "resilience-silo");
                var siloSource = entMan.GetComponent<DeviceLinkSourceComponent>(silo);
                SetLinkRange(siloSource, 100_000f);
                var lathe1 = entMan.SpawnEntity("AutolatheTypan", new EntityCoordinates(home, 0.5f, 0.5f));
                var lathe2 = entMan.SpawnEntity("AutolatheTypan", new EntityCoordinates(home, 1.5f, 0.5f));
                deviceLink.LinkDefaults(null, silo, lathe1);
                deviceLink.LinkDefaults(null, silo, lathe2);
                Assert.That(siloSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { lathe1, lathe2 }),
                    "The silo must be linked to both external lathes before the save");

                // (c) Player in cryostorage: their items are carried to the paused map, so links to them dangle.
                var pod = entMan.SpawnEntity("CryogenicSleepUnit", new EntityCoordinates(home, 2.5f, 0.5f));
                var mob = entMan.SpawnEntity("MobHuman", tileCentre);
                var igniter1 = entMan.SpawnEntity("Igniter", tileCentre);
                var igniter2 = entMan.SpawnEntity("Igniter", tileCentre);
                transform.SetParent(igniter1, mob);
                transform.SetParent(igniter2, mob);
                var signaller = entMan.SpawnEntity("RemoteSignaller", tileCentre);
                metadata.SetEntityName(signaller, "resilience-signaller");
                var signallerSource = entMan.GetComponent<DeviceLinkSourceComponent>(signaller);
                SetLinkRange(signallerSource, 100_000f);
                deviceLink.LinkDefaults(null, signaller, igniter1);
                deviceLink.LinkDefaults(null, signaller, igniter2);
                Assert.That(signallerSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { igniter1, igniter2 }),
                    "The ship signaller must be linked to both cryo player items before the save");
                Assert.That(containerSys.TryGetContainer(pod, "storage", out var podContainer), Is.True,
                    "Cryostorage pod must have its storage container");
                Assert.That(containerSys.Insert(mob, podContainer!), Is.True, "Failed to put the player into cryostorage");
                var contained = entMan.EnsureComponent<CryostorageContainedComponent>(mob);
                contained.Cryostorage = pod;
                cryoSystem.HandleEnterCryostorage((mob, contained), null);
                Assert.That(cryoSystem.IsInPausedMap(mob), Is.True, "The cryoed player must be in the paused map");

                // (d) Crew member on the ship: ShipyardSystem.ExcludeCrew skips them and their items, even if the
                // carrier is a prototype the serializer would otherwise save.
                var crew = entMan.SpawnEntity(SavableCrewId, tileCentre);
                metadata.SetEntityName(crew, "resilience-crew");
                Assert.That(entMan.GetComponent<MetaDataComponent>(crew).EntityPrototype?.MapSavable, Is.True,
                    "The crew dummy must be savable so that only crew exclusion keeps it out of the save");
                var mind = entMan.EnsureComponent<MindContainerComponent>(crew);
                typeof(MindContainerComponent).GetField(nameof(MindContainerComponent.Mind))!.SetValue(mind, (EntityUid?) crew);
                var crewItem1 = entMan.SpawnEntity("Igniter", tileCentre);
                var crewItem2 = entMan.SpawnEntity("Igniter", tileCentre);
                transform.SetParent(crewItem1, crew);
                transform.SetParent(crewItem2, crew);
                var crewSignaller = entMan.SpawnEntity("RemoteSignaller", tileCentre);
                metadata.SetEntityName(crewSignaller, "resilience-crew-signaller");
                var crewSource = entMan.GetComponent<DeviceLinkSourceComponent>(crewSignaller);
                SetLinkRange(crewSource, 100_000f);
                deviceLink.LinkDefaults(null, crewSignaller, crewItem1);
                deviceLink.LinkDefaults(null, crewSignaller, crewItem2);
                Assert.That(crewSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { crewItem1, crewItem2 }),
                    "The ship signaller must be linked to both crew items before the save");

                // (e) Saved box holding two save:false items: StoredItems would get two invalid keys.
                var box = entMan.SpawnEntity("BoxCardboard", tileCentre);
                metadata.SetEntityName(box, "resilience-box");
                var boxStorage = entMan.GetComponent<StorageComponent>(box);
                Assert.That(containerSys.TryGetContainer(box, StorageComponent.ContainerId, out var boxContainer), Is.True,
                    "Box must have its storage container");
                var patch1 = entMan.SpawnEntity("ClothingEyesEyepatchMedical", tileCentre);
                var patch2 = entMan.SpawnEntity("ClothingEyesEyepatchMedical", tileCentre);
                Assert.That(entMan.GetComponent<MetaDataComponent>(patch1).EntityPrototype?.MapSavable, Is.False,
                    "The stored item must be non-savable to reproduce the invalid StoredItems keys");
                Assert.That(containerSys.Insert(patch1, boxContainer!), Is.True, "Failed to insert the first stored item");
                Assert.That(containerSys.Insert(patch2, boxContainer!), Is.True, "Failed to insert the second stored item");
                Assert.That(boxStorage.StoredItems.Count, Is.EqualTo(2));

                yard.SaveShips();

                var path = new ResPath($"/Shipyard/{buyer:N}/{vessel}.yml");
                Assert.That(resources.UserData.Exists(path), Is.True,
                    "SaveShips must write the ship file even with payload, silo, cryo, crew and storage references");
                Assert.That(resources.UserData.TryReadAllText(path, out var saved), Is.True);
                Assert.That(saved, Does.Not.Contain("grantedComponents"),
                    "Runtime component types must not be written to the ship file");
                Assert.That(saved, Does.Not.Contain("- invalid"), "The saved ship must not contain invalid entity references");
                Assert.That(saved, Does.Contain("proto: SignalTrigger"), "SignalTrigger must be saved");
                Assert.That(saved, Does.Contain("proto: ModularGrenade"), "The payload case must be saved");
                Assert.That(saved, Does.Contain("proto: MachineMaterialSiloTypan"), "The silo must be saved");
                Assert.That(saved, Does.Not.Contain(SavableCrewId), "Crew must be excluded from the ship save");

                // Live links are restored after the save instead of being lost by the pruning.
                Assert.That(siloSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { lathe1, lathe2 }),
                    "Live silo links to external lathes must be restored after the save");
                Assert.That(signallerSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { igniter1, igniter2 }),
                    "Live device links to cryoed player items must be restored after the save");
                Assert.That(crewSource.LinkedPorts.Keys, Is.EquivalentTo(new[] { crewItem1, crewItem2 }),
                    "Live device links to crew items must be restored after the save");
                Assert.That(boxStorage.StoredItems.Count, Is.EqualTo(2),
                    "Live storage entries for skipped items must be restored after the save");

                // Recall must load the snapshot back without errors.
                var pausedMapId = entMan.GetComponent<TransformComponent>(mob).MapID;
                entMan.DeleteEntity(ship);
                yard.OnRoundRestart(new RoundRestartCleanupEvent());
                Order(vessel, recall: true);
                Assert.That(mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Count(g => g != home), Is.EqualTo(1),
                    "The saved ship must be recallable in the next round");
                var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Single(g => g != home);
                Assert.That(restored, Is.Not.EqualTo(EntityUid.Invalid));

                EntityUid RestoredEntity(string name)
                {
                    var matches = entMan.EntityQuery<MetaDataComponent>()
                        .Where(m => m.EntityName == name)
                        .Select(m => m.Owner)
                        .ToList();
                    Assert.That(matches, Has.Count.EqualTo(1), $"Expected one restored entity named {name}");
                    return matches[0];
                }

                var restoredGrenade = RestoredEntity("resilience-grenade");
                Assert.That(entMan.HasComponent<TimerTriggerComponent>(restoredGrenade), Is.True,
                    "Granted case components must be restored with the payload case");
                var restoredTrigger = RestoredEntity("resilience-trigger");
                Assert.That(entMan.HasComponent<PayloadTriggerComponent>(restoredTrigger), Is.True);

                var restoredSilo = RestoredEntity("resilience-silo");
                Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(restoredSilo).LinkedPorts, Is.Empty,
                    "The restored silo must not keep links to entities outside the saved grid");
                var restoredSignaller = RestoredEntity("resilience-signaller");
                Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(restoredSignaller).LinkedPorts, Is.Empty,
                    "The restored signaller must not keep links to cryoed players' items");
                var restoredCrewSignaller = RestoredEntity("resilience-crew-signaller");
                Assert.That(entMan.GetComponent<DeviceLinkSourceComponent>(restoredCrewSignaller).LinkedPorts, Is.Empty,
                    "The restored signaller must not keep links to crew items");
                var restoredBox = RestoredEntity("resilience-box");
                Assert.That(entMan.GetComponent<StorageComponent>(restoredBox).StoredItems, Is.Empty,
                    "The restored box must not keep StoredItems keys for non-savable items");
                Assert.That(entMan.EntityQuery<MetaDataComponent>().Any(m => m.EntityName == "resilience-crew"), Is.False,
                    "Crew must not be restored from the ship file");

                // Clean up the paused cryo map and the buyer directory created by this test.
                if (mapSystem.MapExists(pausedMapId))
                    mapSystem.DeleteMap(pausedMapId);
                entMan.DeleteEntity(lathe1);
                entMan.DeleteEntity(lathe2);
                entMan.DeleteEntity(pod);
                var directory = new ResPath($"/Shipyard/{buyer:N}");
                if (resources.UserData.Exists(directory))
                    resources.UserData.Delete(directory);
            });
        }
        finally
        {
            logMan.RootSawmill.RemoveHandler(errors);
        }

        var saveErrors = errors.Snapshot()
            .Where(message =>
                message.Contains("Caught exception while serializing")
                || message.Contains("Caught exception while trying to serialize")
                || message.Contains("Encountered a reference to a missing entity")
                || message.Contains("Encountered a reference to a deleted entity")
                || message.Contains("Encountered an invalid EntityUid reference")
                || message.Contains("An item with the same key has already been added")
                || message.Contains("No type serializer or data definition found"))
            .ToArray();
        Assert.That(saveErrors, Is.Empty, string.Join('\n', saveErrors));

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static void SetLinkRange(DeviceLinkSourceComponent source, float range) =>
        typeof(DeviceLinkSourceComponent).GetField(nameof(DeviceLinkSourceComponent.Range))!.SetValue(source, range);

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
