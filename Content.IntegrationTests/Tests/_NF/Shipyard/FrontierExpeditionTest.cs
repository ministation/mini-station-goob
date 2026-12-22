// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.GameTicking;
using Content.Server.Salvage.Expeditions;
using Content.Server.Station.Systems;
using Content.Server._NF.Salvage.Expeditions;
using Content.Server._NF.Salvage.Expeditions.Structure;
using Content.Shared.GameTicking;
using Content.Shared.Salvage;
using Content.Shared.Salvage.Expeditions;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared._NF.CCVar;
using Content.Shared._NF.Shuttles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class FrontierExpeditionTest
{
    [TestCase(SalvageMissionType.Destruction, "NFModerate", 42)]
    [TestCase(SalvageMissionType.Elimination, "NFHazardous", 73)]
    [TestCase(SalvageMissionType.Elimination, "NFModerate", 77)]
    [TestCase(SalvageMissionType.Destruction, "NFHazardous", 19)]
    [TestCase(SalvageMissionType.Destruction, "NFExtreme", 37)]
    [TestCase(SalvageMissionType.Elimination, "NFExtreme", 38)]
    public async Task MissionRoundTrip(SalvageMissionType kind, string difficulty, int seed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
        });
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var em = server.ResolveDependency<IEntityManager>();
        await server.WaitPost(() =>
        {
            // Exercise the default timings on one route. Shorten travel only on the others.
            if (seed != 42)
                server.CfgMan.SetCVar(NFCCVars.SalvageExpeditionTravelTime, 2f);
        });
        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound);
        var map = await pair.CreateTestMap();
        EntityUid ship = default;
        EntityUid console = default;
        EntityUid remote = default;
        SalvageExpeditionDataComponent data = default!;
        await server.WaitAssertion(() =>
        {
            var station = em.SpawnEntity(null, new MapCoordinates(Vector2.Zero, map.MapId));
            em.EnsureComponent<StationDataComponent>(station);
            data = em.EnsureComponent<SalvageExpeditionDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);
            remote = em.SpawnEntity("ComputerSalvageExpedition", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var loader = server.System<MapLoaderSystem>();
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/Shuttles/Expedition/aegis.yml"),
                out var grid, offset: new Vector2(500, 500)), Is.True);
            ship = grid!.Value.Owner;
            server.System<StationSystem>().AddGridToStation(station, ship);
            var drive = em.GetComponent<FTLDriveComponent>(ship);
            if (seed != 42)
                drive.Data.ArrivalTime = 1f;
            console = em.EntityQuery<SalvageExpeditionConsoleComponent>().Single(c =>
                em.GetComponent<TransformComponent>(c.Owner).GridUid == ship).Owner;
        });
        await PoolManager.WaitUntil(server, () => data.Missions.Count > 0);
        await server.WaitAssertion(() =>
        {
            var mission = data.Missions.Values.First(m => m.Difficulty == difficulty);
            mission.Seed = seed;
            mission.MissionType = kind;
            em.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = mission.Index });
            Assert.That(data.Claimed, Is.True);
        });
        await PoolManager.WaitUntil(server, () => data.CanFinish || !data.Claimed, 6000, 10);
        SalvageExpeditionComponent expedition = default!;
        await server.WaitAssertion(() =>
        {
            Assert.That(data.CanFinish, Is.True, "Mission generation or FTL failed");
            em.EventBus.RaiseLocalEvent(remote, new FinishSalvageMessage());
            Assert.That(data.CanFinish, Is.True, "A remote console must not consume the early return");
            var destination = em.GetComponent<TransformComponent>(ship).MapUid!.Value;
            expedition = em.GetComponent<SalvageExpeditionComponent>(destination);
            var targets = kind == SalvageMissionType.Destruction
                ? em.GetComponent<SalvageDestructionExpeditionComponent>(destination).Structures
                : em.GetComponent<SalvageEliminationExpeditionComponent>(destination).Megafauna;
            Assert.That(targets, Is.Not.Empty);
            foreach (var target in targets.ToArray())
                em.DeleteEntity(target);
        });
        await PoolManager.WaitUntil(server, () => expedition.Completed);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<FTLComponent>(ship), Is.True, "Arrival cooldown should still be active");
            em.EventBus.RaiseLocalEvent(console, new FinishSalvageMessage());
            Assert.That(data.CanFinish, Is.False);
        });
        await PoolManager.WaitUntil(server, () => !data.Claimed && em.EntityExists(ship) &&
            em.GetComponent<TransformComponent>(ship).MapID == ticker.DefaultMap, 6000, 10);
        await server.WaitAssertion(() =>
        {
            Assert.That(data.Cooldown, Is.True);
            em.EventBus.RaiseLocalEvent(console, new ClaimSalvageMessage { Index = data.Missions.Keys.First() });
            Assert.That(data.Claimed, Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
