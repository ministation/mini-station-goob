// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.CrewManifest;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.StationRecords;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using ClientCrewManifestSystem = Content.Client.CrewManifest.CrewManifestSystem;
using ClientCrewManifestUi = Content.Client.CrewManifest.CrewManifestUi;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class OutpostCrewManifestTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";

    [Test]
    public async Task StationAndOutpostManifestsListOnlyTheirOwnCrew()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var manifests = server.System<CrewManifestSystem>();
        var records = server.System<StationRecordsSystem>();
        var inventory = server.System<InventorySystem>();
        var session = pair.Player;
        Assert.That(session, Is.Not.Null, "Connected pair must expose a player session.");

        EntityUid station = default;
        EntityUid emptyStation = default;
        EntityUid stationMob = default;
        EntityUid outpostGrid = default;
        EntityUid emptyOutpostGrid = default;
        EntityUid pirateOutpostGrid = default;
        EntityUid outpostMob = default;
        EntityUid pirateGuestMob = default;
        EntityUid stationPda = default;
        EntityUid outpostPda = default;
        StationRecordKey pilotKey = default;

        await server.WaitPost(() =>
        {
            var mapSystem = server.System<SharedMapSystem>();
            var xformSystem = server.System<SharedTransformSystem>();
            var stationSystem = server.System<StationSystem>();
            var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

            EntityUid MakeGrid(float x)
            {
                var grid = mapSystem.CreateGridEntity(map.MapId);
                mapSystem.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
                xformSystem.SetWorldPosition(grid.Owner, new Vector2(x, 0f));
                return grid.Owner;
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            entMan.System<MetaDataSystem>().SetEntityName(station, "Manifest Test Station");
            emptyStation = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            entMan.System<MetaDataSystem>().SetEntityName(emptyStation, "Empty Manifest Station");
            var stationGrid = MakeGrid(0f);
            stationSystem.AddGridToStation(station, stationGrid);

            EntityUid MakeOutpost(float x, string nameLoc, params ProtoId<JobPrototype>[] jobs)
            {
                var grid = MakeGrid(x);
                stationSystem.AddGridToStation(station, grid);
                var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(grid);
                lateJoin.Name = nameLoc;
                lateJoin.Jobs = new List<ProtoId<JobPrototype>>(jobs);
                return grid;
            }

            outpostGrid = MakeOutpost(20f, "latejoin-outpost-security-name", Pilot);
            emptyOutpostGrid = MakeOutpost(40f, "latejoin-outpost-trade-name", Passenger);
            pirateOutpostGrid = MakeOutpost(60f, "latejoin-outpost-pirate-name", Passenger);
            entMan.AddComponent<PirateOutpostComponent>(pirateOutpostGrid);

            var stationProfile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Station Crew");
            var outpostProfile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Outpost Pilot");
            var pirateGuestProfile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Cove Guest");

            stationMob = spawning.SpawnPlayerMob(new EntityCoordinates(stationGrid, 0.5f, 0.5f), Passenger, stationProfile, station);
            outpostMob = spawning.SpawnPlayerMob(new EntityCoordinates(outpostGrid, 0.5f, 0.5f), Pilot, outpostProfile, station);
            pirateGuestMob = spawning.SpawnPlayerMob(new EntityCoordinates(pirateOutpostGrid, 0.5f, 0.5f), Passenger, pirateGuestProfile, station);

            Assert.That(inventory.TryGetSlotEntity(stationMob, "id", out var stationId), Is.True,
                "Station player must have a PDA in the ID slot.");
            Assert.That(inventory.TryGetSlotEntity(outpostMob, "id", out var outpostId), Is.True,
                "Outpost player must have a PDA in the ID slot.");
            stationPda = stationId.Value;
            outpostPda = outpostId.Value;

            // The ticker always reports the owning station here, so the origin is derived from the mob's grid.
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                stationMob, session!, Passenger, false, false, 1, station, stationProfile));
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                outpostMob, session!, Pilot, true, false, 2, station, outpostProfile));
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                pirateGuestMob, session!, Passenger, true, false, 3, station, pirateGuestProfile));
        });

        await server.WaitAssertion(() =>
        {
            var (stationName, stationEntries) = manifests.GetCrewManifest(station);
            Assert.That(stationName, Is.EqualTo("Manifest Test Station"));
            Assert.That(stationEntries, Is.Not.Null);
            Assert.That(stationEntries!.Entries.Select(e => e.Name), Is.EquivalentTo(new[] { "Station Crew" }),
                "The station manifest must list only crew that spawned on the station.");

            var (outpostName, outpostEntries) = manifests.GetCrewManifest(outpostGrid);
            Assert.That(outpostName, Is.EqualTo(Loc.GetString("latejoin-outpost-security-name")));
            Assert.That(outpostEntries, Is.Not.Null);
            Assert.That(outpostEntries!.Entries.Select(e => e.Name), Is.EquivalentTo(new[] { "Outpost Pilot" }),
                "The outpost manifest must list only crew that spawned on that outpost.");

            var (emptyName, emptyEntries) = manifests.GetCrewManifest(emptyOutpostGrid);
            Assert.Multiple(() =>
            {
                Assert.That(emptyName, Is.EqualTo(Loc.GetString("latejoin-outpost-trade-name")));
                Assert.That(emptyEntries, Is.Not.Null, "An outpost without crew must return an empty manifest, not null.");
                Assert.That(emptyEntries!.Entries, Is.Empty);
            });

            var (pirateName, pirateEntries) = manifests.GetCrewManifest(pirateOutpostGrid);
            Assert.Multiple(() =>
            {
                Assert.That(pirateName, Is.EqualTo(Loc.GetString("latejoin-outpost-pirate-name")));
                Assert.That(pirateEntries, Is.Not.Null);
                Assert.That(pirateEntries!.Entries.Select(e => e.Name), Is.EquivalentTo(new[] { "Cove Guest" }),
                    "An outpost manifest must list its own crew regardless of job.");
            });

            Assert.Multiple(() =>
            {
                Assert.That(manifests.ResolveManifestOwner(stationPda), Is.EqualTo(station),
                    "PDA in a station player's inventory must resolve to the station.");
                Assert.That(manifests.ResolveManifestOwner(outpostPda), Is.EqualTo(outpostGrid),
                    "PDA in an outpost player's inventory must resolve to that outpost.");
                Assert.That(manifests.ResolveManifestOwner(stationMob), Is.EqualTo(station));
                Assert.That(manifests.ResolveManifestOwner(outpostMob), Is.EqualTo(outpostGrid));
                Assert.That(manifests.ResolveManifestOwner(outpostGrid), Is.EqualTo(outpostGrid));
                Assert.That(manifests.ResolveManifestOwner(pirateGuestMob), Is.EqualTo(pirateOutpostGrid));
            });

            var (emptyStationName, emptyStationEntries) = manifests.GetCrewManifest(emptyStation);
            Assert.Multiple(() =>
            {
                Assert.That(emptyStationName, Is.EqualTo("Empty Manifest Station"));
                Assert.That(emptyStationEntries, Is.Not.Null, "A station without crew must still return an empty manifest.");
                Assert.That(emptyStationEntries!.Entries, Is.Empty);
            });

            foreach (var (id, record) in records.GetRecordsOfType<GeneralStationRecord>(station))
            {
                if (record.Name == "Outpost Pilot")
                    pilotKey = new StationRecordKey(id, station);
            }

            Assert.That(pilotKey.IsValid(), Is.True, "The outpost pilot record must exist on the station.");
        });

        // Removing the outpost marker must move its records back to the owning station instead of orphaning them.
        await server.WaitPost(() =>
        {
            entMan.RemoveComponent<LateJoinOutpostComponent>(outpostGrid);
            records.Synchronize(pilotKey);
        });

        await server.WaitAssertion(() =>
        {
            var (_, stationEntries) = manifests.GetCrewManifest(station);
            Assert.Multiple(() =>
            {
                Assert.That(records.GetRecordOrigin(pilotKey), Is.EqualTo(station),
                    "A record of an outpost that lost LateJoinOutpostComponent must fall back to the station.");
                Assert.That(manifests.ResolveManifestOwner(outpostMob), Is.EqualTo(station));
                Assert.That(stationEntries, Is.Not.Null);
                Assert.That(stationEntries!.Entries.Select(e => e.Name), Is.EquivalentTo(new[] { "Station Crew", "Outpost Pilot" }),
                    "Fallback records must appear in the station manifest after it is rebuilt.");
            });
        });

        await server.WaitPost(() =>
        {
            entMan.DeleteEntity(station);
            entMan.DeleteEntity(emptyStation);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ManifestRequestOpensOwnManifestForStationAndOutpost()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var session = pair.Player;
        Assert.That(session, Is.Not.Null, "Connected pair must expose a player session.");

        EntityUid station = default;
        NetEntity netStation = default;
        NetEntity netOutpost = default;

        await server.WaitPost(() =>
        {
            var mapSystem = server.System<SharedMapSystem>();
            var xformSystem = server.System<SharedTransformSystem>();
            var stationSystem = server.System<StationSystem>();
            var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

            EntityUid MakeGrid(float x)
            {
                var grid = mapSystem.CreateGridEntity(map.MapId);
                mapSystem.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
                xformSystem.SetWorldPosition(grid.Owner, new Vector2(x, 0f));
                return grid.Owner;
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            entMan.System<MetaDataSystem>().SetEntityName(station, "Manifest Test Station");
            var stationGrid = MakeGrid(0f);
            stationSystem.AddGridToStation(station, stationGrid);

            var outpostGrid = MakeGrid(20f);
            stationSystem.AddGridToStation(station, outpostGrid);
            var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(outpostGrid);
            lateJoin.Name = "latejoin-outpost-security-name";
            lateJoin.Jobs = new List<ProtoId<JobPrototype>> { Pilot };

            netStation = entMan.GetNetEntity(station);
            netOutpost = entMan.GetNetEntity(outpostGrid);

            var stationProfile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Station Crew");
            var outpostProfile = HumanoidCharacterProfile.RandomWithSpecies("Human").WithName("Outpost Pilot");
            var stationMob = spawning.SpawnPlayerMob(new EntityCoordinates(stationGrid, 0.5f, 0.5f), Passenger, stationProfile, station);
            var outpostMob = spawning.SpawnPlayerMob(new EntityCoordinates(outpostGrid, 0.5f, 0.5f), Pilot, outpostProfile, station);

            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                stationMob, session!, Passenger, false, false, 1, station, stationProfile));
            entMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                outpostMob, session!, Pilot, true, false, 2, station, outpostProfile));
        });

        await pair.RunTicksSync(5);

        var expectedOutpostName = string.Empty;
        await client.WaitAssertion(() => expectedOutpostName = Loc.GetString("latejoin-outpost-security-name"));

        var clientManifest = client.System<ClientCrewManifestSystem>();
        await client.WaitPost(() => clientManifest.RequestCrewManifest(netOutpost));

        var outpostWindow = await WaitForManifestWindow(pair, expectedOutpostName);
        var outpostTexts = new List<string>();
        await client.WaitAssertion(() => CollectRichText(outpostWindow, outpostTexts));
        Assert.Multiple(() =>
        {
            Assert.That(outpostTexts.Any(t => t.Contains("Outpost Pilot")), Is.True,
                "Late-join manifest for an outpost must list its own crew.");
            Assert.That(outpostTexts.Any(t => t.Contains("Station Crew")), Is.False,
                "Late-join manifest for an outpost must not list station crew.");
        });

        await client.WaitPost(() => clientManifest.RequestCrewManifest(netStation));

        var stationWindow = await WaitForManifestWindow(pair, "Manifest Test Station");
        var stationTexts = new List<string>();
        await client.WaitAssertion(() => CollectRichText(stationWindow, stationTexts));
        Assert.Multiple(() =>
        {
            Assert.That(stationTexts.Any(t => t.Contains("Station Crew")), Is.True,
                "Late-join manifest for the station must list its own crew.");
            Assert.That(stationTexts.Any(t => t.Contains("Outpost Pilot")), Is.False,
                "Late-join manifest for the station must not list outpost crew.");
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static async Task<ClientCrewManifestUi> WaitForManifestWindow(TestPair pair, string stationName)
    {
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        ClientCrewManifestUi? window = null;
        for (var i = 0; i < 60 && window == null; i++)
        {
            await pair.RunTicksSync(1);
            await pair.Client.WaitAssertion(() =>
            {
                window = ui.WindowRoot.Children
                    .OfType<ClientCrewManifestUi>()
                    .FirstOrDefault(w => w.IsOpen && w.FindControl<Label>("StationName").Text == stationName);
            });
        }

        Assert.That(window, Is.Not.Null, $"Manifest window for '{stationName}' did not open.");
        return window!;
    }

    private static void CollectRichText(Control root, List<string> texts)
    {
        if (root is RichTextLabel rich && rich.Text is { Length: > 0 } text)
            texts.Add(text);

        foreach (var child in root.Children)
            CollectRichText(child, texts);
    }
}
