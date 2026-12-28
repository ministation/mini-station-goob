// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Station.Systems;
using Content.Server._Mini.Payroll;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Content.Shared.UserInterface;
using Content.Shared._NF.Shipyard;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class BlackMarketShipyardTest
{
    private static readonly (string Id, int Price, VesselSize Size, VesselEngine Engine)[] BlackMarketVessels =
    {
        ("Barnacle", 20000, VesselSize.Small, VesselEngine.Plasma),
        ("Bocakillo", 35000, VesselSize.Small, VesselEngine.Plasma),
        ("Falcon", 70000, VesselSize.Medium, VesselEngine.Plasma),
        ("Menace", 21000, VesselSize.Small, VesselEngine.Plasma),
        ("Moray", 23000, VesselSize.Small, VesselEngine.Plasma),
        ("Schooner", 60000, VesselSize.Medium, VesselEngine.Uranium),
        ("Turncoat", 85000, VesselSize.Medium, VesselEngine.Uranium),
    };

    private static string MapPath(string vesselId) =>
        $"/Maps/_NF/Shuttles/BlackMarket/{vesselId.ToLowerInvariant()}.yml";

    [Test]
    public async Task BlackMarketPrototypesAndConsole()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            var console = protoMan.Index<EntityPrototype>("ComputerShipyardBlackMarket");
            Assert.That(console.TryGetComponent<ShipyardConsoleComponent>(out var consoleComp, compFact), Is.True,
                "Black market console needs ShipyardConsole");
            Assert.That(console.TryGetComponent<AccessReaderComponent>(out _, compFact), Is.False,
                "Black market console must be public (no AccessReader)");
            Assert.That(console.TryGetComponent<ActivatableUIRequiresAccessComponent>(out _, compFact), Is.False,
                "Black market console must be public (no ActivatableUIRequiresAccess)");
            Assert.That(console.TryGetComponent<ActivatableUIComponent>(out var activatable, compFact), Is.True,
                "Black market console needs ActivatableUI");
            Assert.Multiple(() =>
            {
                Assert.That(consoleComp!.Groups, Is.EquivalentTo(new[] { VesselGroup.BlackMarket }),
                    "Black market console must only sell BlackMarket vessels");
                Assert.That(consoleComp.Telecrystals, Is.False,
                    "Black market console must charge credits from the personal wallet");
                Assert.That(activatable!.Key, Is.EqualTo(ShipyardConsoleUiKey.Shipyard),
                    "Black market console must use the shipyard UI key");
            });

            foreach (var (id, price, size, engine) in BlackMarketVessels)
            {
                Assert.That(protoMan.TryIndex<VesselPrototype>(id, out var vessel), Is.True, $"{id} must exist");
                Assert.Multiple(() =>
                {
                    Assert.That(vessel!.Abstract, Is.False, id);
                    Assert.That(vessel.Group, Is.EqualTo(VesselGroup.BlackMarket), id);
                    Assert.That(vessel.Price, Is.EqualTo(price), id);
                    Assert.That(vessel.GetPrice(false), Is.EqualTo(price), id);
                    Assert.That(vessel.Category, Is.EqualTo(size), id);
                    Assert.That(vessel.Classes, Does.Contain(VesselClass.Pirate), id);
                    Assert.That(vessel.Engines, Does.Contain(engine), id);
                    Assert.That(vessel.ShuttlePath.ToString(), Is.EqualTo(MapPath(id)), id);
                    Assert.That(vessel.AddComponents.TryGetValue("IFF", out var iffEntry), Is.True, id);
                    var iff = (IFFComponent) iffEntry.Component!;
                    Assert.That((iff.Flags & IFFFlags.IsPlayerShuttle) != 0, Is.True, id);
                    Assert.That((iff.Flags & IFFFlags.HideLabel) != 0, Is.True,
                        $"{id} must hide its IFF label");
                });
            }

            var blackMarket = protoMan.EnumeratePrototypes<VesselPrototype>()
                .Where(v => !v.Abstract && v.Group == VesselGroup.BlackMarket)
                .Select(v => v.ID)
                .OrderBy(id => id)
                .ToArray();
            Assert.That(blackMarket, Is.EquivalentTo(BlackMarketVessels.Select(v => v.Id).OrderBy(id => id)),
                "BlackMarket group must contain exactly the listed pirate shuttle prototypes");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlackMarketConsoleOffersOnlyBlackMarketVessels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        EntityUid console = default;

        await server.WaitPost(() =>
        {
            console = entMan.SpawnEntity("ComputerShipyardBlackMarket",
                new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            var state = yard.BuildState(comp, Guid.NewGuid(), 50000, true, false);
            var offered = state.Vessels.Select(v => v.Id).ToArray();
            Assert.That(offered, Is.EquivalentTo(BlackMarketVessels.Select(v => v.Id)),
                "Black market console must offer exactly the listed pirate vessels");
            Assert.That(offered, Does.Not.Contain("Prospector"),
                "Black market console must not offer civilian vessels");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlackMarketMapsLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var (id, _, _, _) in BlackMarketVessels)
            {
                var path = MapPath(id);
                mapSystem.CreateMap(out var mapId);
                try
                {
                    Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True,
                        $"Failed to load {path}");
                    Assert.That(grid, Is.Not.Null, path);
                    var ship = grid!.Value.Owner;
                    Assert.That(entMan.HasComponent<ShuttleComponent>(ship), Is.True,
                        $"{id} must be a shuttle");
                    Assert.That(entMan.HasComponent<MapGridComponent>(ship), Is.True, id);
                }
                finally
                {
                    mapSystem.DeleteMap(mapId);
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BlackMarketConsoleDebitsCreditWallet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Dirty = true,
            DummyTicker = false,
            InLobby = true,
        });

        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitPost(() =>
        {
            ticker.SetGamePreset("Sandbox");
            ticker.ClearGameRules();
            ticker.ToggleReadyAll(true);
            ticker.StartRound(force: true);
        });

        await PoolManager.WaitUntil(server,
            () => ticker.RunLevel == GameRunLevel.InRound && pair.Player?.AttachedEntity != null,
            maxTicks: 600);

        var session = pair.Player!;
        var mob = session.AttachedEntity!.Value;
        var db = server.ResolveDependency<IServerDbManager>();
        var user = session.UserId.UserId;
        await db.ChangePayrollBalance(user, false, 30000);
        var before = await db.ChangePayrollBalance(user, false, 0);
        var beforeTc = await db.ChangePayrollBalance(user, true, 0);

        var entities = server.ResolveDependency<IEntityManager>();
        var maps = server.System<SharedMapSystem>();
        var stations = server.System<StationSystem>();
        var map = await pair.CreateTestMap();
        var mapId = map.MapId;
        var grids = 0;
        EntityUid console = default;
        await server.WaitAssertion(() =>
        {
            var station = entities.SpawnEntity(null, new MapCoordinates(Vector2.Zero, mapId));
            entities.EnsureComponent<StationDataComponent>(station);
            stations.AddGridToStation(station, map.Grid.Owner);
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            server.System<SharedTransformSystem>().SetCoordinates(mob, coords);
            console = entities.SpawnEntity("ComputerShipyardBlackMarket", coords);
            Assert.That(server.System<PayrollSystem>().CanUseShipyard(mob, console, out var owner), Is.True);
            Assert.That(owner, Is.EqualTo(user));
            grids = maps.GetAllGrids(mapId).Count();
            var msg = new ShipyardConsolePurchaseMessage("Menace") { Actor = mob };
            entities.EventBus.RaiseLocalEvent(console, msg);
        });

        await PoolManager.WaitUntil(server, () => maps.GetAllGrids(mapId).Count() > grids, maxTicks: 600);
        var after = await db.ChangePayrollBalance(user, false, 0);
        Assert.That(after?.Credits, Is.EqualTo(before!.Value.Credits - 21000),
            "Black market shipyard must debit the personal credit wallet");
        var afterTc = await db.ChangePayrollBalance(user, true, 0);
        Assert.That(afterTc?.Telecrystals, Is.EqualTo(beforeTc!.Value.Telecrystals),
            "Black market shipyard must not touch the telecrystal wallet");

        await server.WaitAssertion(() =>
        {
            var yard = server.System<ShipyardSystem>();
            var marketState = yard.BuildState(entities.GetComponent<ShipyardConsoleComponent>(console), user, 0, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(marketState.Owned.Select(o => o.Vessel.ToString()), Does.Contain("Menace"),
                    "The bought pirate shuttle must be stored in the pirate faction hangar");
                Assert.That(marketState.SlotsUsed, Is.EqualTo(1),
                    "The pirate shuttle must use the pirate faction slot");
            });

            var publicConsole = entities.SpawnEntity("ComputerShipyardPublic", new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f));
            var publicState = yard.BuildState(entities.GetComponent<ShipyardConsoleComponent>(publicConsole), user, 0, true, false);
            Assert.Multiple(() =>
            {
                Assert.That(publicState.Owned, Is.Empty, "The civilian hangar must not contain pirate shuttles");
                Assert.That(publicState.SlotsUsed, Is.Zero, "Pirate shuttles must not use civilian slots");
            });

            yard.SaveShips();
            var stored = new ResPath($"/Shipyard/{user:N}/Menace.yml");
            Assert.That(server.ResolveDependency<IResourceManager>().UserData.Exists(stored), Is.True,
                "The pirate shuttle must be saved to the owner's hangar");
            yard.OnRoundRestart(new RoundRestartCleanupEvent());
        });
        await pair.CleanReturnAsync();
    }
}
