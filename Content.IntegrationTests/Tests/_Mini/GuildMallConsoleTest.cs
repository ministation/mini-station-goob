// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.TypanWar;
using Content.Server.AlertLevel;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Communications;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class GuildMallConsoleTest
{
    [Test]
    public async Task ConsoleManagesShieldSectorCodeAndAnnouncements()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid generator = default;
        EntityUid console = default;
        EntityUid comms = default;
        EntityUid master = default;
        EntityUid stranger = default;
        EntityUid station = default;

        await server.WaitPost(() =>
        {
            var grid = map.Grid.Owner;
            var stationSystem = server.System<StationSystem>();
            var accessSystem = server.System<SharedAccessSystem>();
            var transformSystem = server.System<SharedTransformSystem>();
            var mapSystem = server.System<SharedMapSystem>();
            var tileDef = server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = 0; x <= 5; x++)
            {
                for (var y = 0; y <= 3; y++)
                    mapSystem.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), new Tile(tileDef.TileId));
            }

            entMan.EnsureComponent<AdventurerOutpostComponent>(grid);
            var alert = entMan.EnsureComponent<AlertLevelComponent>(grid);
            alert.AlertLevelPrototype = "stationAlerts";

            var shield = entMan.AddComponent<SectorDeflectorComponent>(grid);
            shield.Outpost = true;

            generator = entMan.SpawnEntity("SectorDeflectorGenerator",
                new EntityCoordinates(grid, new Vector2(1.5f, 1.5f)));
            transformSystem.AnchorEntity(generator);
            console = entMan.SpawnEntity("ComputerGuildMasterConsole",
                new EntityCoordinates(grid, new Vector2(2.5f, 1.5f)));
            comms = entMan.SpawnEntity("ComputerComms",
                new EntityCoordinates(grid, new Vector2(2.5f, 2.5f)));

            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            stationSystem.AddGridToStation(station, grid);
            var stationAlert = entMan.GetComponent<AlertLevelComponent>(station);
            stationAlert.AlertLevels = server.ProtoMan.Index<AlertLevelPrototype>("stationAlerts");
            stationAlert.CurrentLevel = "green";

            var job = server.ProtoMan.Index<JobPrototype>("AdventurerGuildMaster");
            master = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new Vector2(3.5f, 1.5f)));
            entMan.EnsureComponent<GuildMallManagerComponent>(master);
            entMan.EnsureComponent<AccessComponent>(master);
            accessSystem.SetAccessToJob(master, job, extended: false);

            stranger = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new Vector2(3.5f, 2.5f)));
            entMan.EnsureComponent<AccessComponent>(stranger);
            accessSystem.SetAccessToJob(stranger, job, extended: false);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var generatorComp = entMan.GetComponent<DeflectorGeneratorComponent>(generator);
            var shield = entMan.GetComponent<SectorDeflectorComponent>(grid);
            var gridAlert = entMan.GetComponent<AlertLevelComponent>(grid);
            var stationAlert = entMan.GetComponent<AlertLevelComponent>(station);
            var power = server.System<SectorDeflectorPowerSystem>();

            Assert.That(generatorComp.Enabled, Is.True);
            Assert.That(power.TryPower(grid, shield), Is.True);

            // An outpost comms console must not be able to change the station code.
            entMan.EventBus.RaiseLocalEvent(comms,
                new CommunicationsConsoleSetAlertLevelMessage("red") { Actor = master });
            Assert.That(stationAlert.CurrentLevel, Is.EqualTo("green"),
                "trade outpost comms console must not change the station alert level");

            // A mob with the job access but without the guild master manager component cannot control the console.
            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallToggleShieldMessage { Actor = stranger, UiKey = GuildMallConsoleUiKey.Key });
            Assert.That(generatorComp.Enabled, Is.True, "only the guild master may control the console");

            // Guild master toggles the shield off and back on.
            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallToggleShieldMessage { Actor = master, UiKey = GuildMallConsoleUiKey.Key });
            Assert.That(generatorComp.Enabled, Is.False);
            Assert.That(power.TryPower(grid, shield), Is.False);

            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallToggleShieldMessage { Actor = master, UiKey = GuildMallConsoleUiKey.Key });
            Assert.That(generatorComp.Enabled, Is.True);
            Assert.That(power.TryPower(grid, shield), Is.True);

            // Guild master sets the sector code; the station code stays untouched.
            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallSetLevelMessage("red") { Actor = master, UiKey = GuildMallConsoleUiKey.Key });
            Assert.That(gridAlert.CurrentLevel, Is.EqualTo("red"));
            Assert.That(stationAlert.CurrentLevel, Is.EqualTo("green"),
                "setting the sector code must not change the station alert level");

            // Announcements apply the cooldown and reject spam.
            var consoleComp = entMan.GetComponent<GuildMallConsoleComponent>(console);
            var before = consoleComp.NextAnnouncement;
            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallAnnounceMessage("meeting", string.Empty) { Actor = master, UiKey = GuildMallConsoleUiKey.Key });
            var afterFirst = consoleComp.NextAnnouncement;
            Assert.That(afterFirst, Is.GreaterThan(before));

            entMan.EventBus.RaiseLocalEvent(console,
                new GuildMallAnnounceMessage(string.Empty, "second") { Actor = master, UiKey = GuildMallConsoleUiKey.Key });
            Assert.That(consoleComp.NextAnnouncement, Is.EqualTo(afterFirst),
                "announcements must respect the cooldown");
        });

        await pair.CleanReturnAsync();
    }
}
