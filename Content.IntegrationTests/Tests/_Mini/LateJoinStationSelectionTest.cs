// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.Latejoin;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class LateJoinStationSelectionTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";

    [Test]
    public async Task SelectedOutpostSurvivesJobSlotUpdates()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            DummyTicker = false,
            Connected = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var stationJobs = server.System<StationJobsSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var xformSystem = server.System<SharedTransformSystem>();
        var stationSystem = server.System<StationSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];

        EntityUid station = default;
        EntityUid outpost = default;
        await server.WaitPost(() =>
        {
            var grid = map.Grid;
            for (var x = -2; x <= 2; x++)
            {
                for (var y = -2; y <= 2; y++)
                    mapSystem.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, grid.Owner);
            stationJobs.TrySetJobSlot(station, Passenger, 5, true);

            var outpostGrid = mapSystem.CreateGridEntity(map.MapId);
            outpost = outpostGrid.Owner;
            xformSystem.SetWorldPosition(outpost, new Vector2(30f, 0f));
            mapSystem.SetTile(outpost, outpostGrid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
            stationSystem.AddGridToStation(station, outpost);
            var lateJoin = entMan.AddComponent<LateJoinOutpostComponent>(outpost);
            lateJoin.Name = "latejoin-outpost-trade-name";
            lateJoin.Jobs = new List<ProtoId<JobPrototype>> { Passenger };
            lateJoin.JobCounts[Passenger] = 2;
        });

        await pair.RunTicksSync(10);

        NetEntity netStation = default;
        NetEntity netOutpost = default;
        await server.WaitPost(() =>
        {
            netStation = entMan.GetNetEntity(station);
            netOutpost = entMan.GetNetEntity(outpost);
        });

        StationsListControl? control = null;
        await client.WaitAssertion(() =>
        {
            control = new StationsListControl();
            var outpostItem = control.StationsItemList.FirstOrDefault(i => (NetEntity) i.Metadata! == netOutpost);
            Assert.That(outpostItem, Is.Not.Null, "Outpost must be present in the late-join station list.");
            outpostItem!.Selected = true;
            Assert.That(control.Selected, Is.EqualTo(netOutpost));
        });

        // A slot update on the station used to rebuild the list and reset the selection to its first item.
        await server.WaitPost(() => stationJobs.TrySetJobSlot(station, Passenger, 4));
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(control!.Selected, Is.EqualTo(netOutpost),
                "Late-join menu must keep the selected outpost after a job slot update.");
            Assert.That(control.StationsItemList.FirstOrDefault(i => (NetEntity) i.Metadata! == netStation), Is.Not.Null);
            Assert.That(control.StationsItemList.FirstOrDefault(i => (NetEntity) i.Metadata! == netOutpost), Is.Not.Null);
            control.Dispose();
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }
}
