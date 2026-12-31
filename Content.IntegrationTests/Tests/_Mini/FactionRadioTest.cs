// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.Typan;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Radio.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class FactionRadioTest
{
    [Test]
    public async Task FactionHeadsetsOnlyHaveFactionChannel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var inv = server.System<InventorySystem>();
        var spawning = server.System<StationSpawningSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var (job, expected) in new[] { ("NFPirate", "Freelance"), ("TypanPatrol", "Typan") })
            {
                // IPC has no ears slot, so pin a species that can wear the faction headset.
                var mob = spawning.SpawnPlayerMob(map.GridCoords, job, HumanoidCharacterProfile.RandomWithSpecies("Human"), station: null);
                Assert.That(inv.TryGetSlotEntity(mob, "ears", out var ears), Is.True, $"{job} ears");
                var holder = entMan.GetComponent<EncryptionKeyHolderComponent>(ears!.Value);
                Assert.That(holder.Channels.Select(c => c.Id), Is.EquivalentTo(new[] { expected }), $"{job} channels");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FactionArrivalChannelMatchesOutpostRole()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var ticker = server.System<GameTicker>();
        var mapSystem = server.System<SharedMapSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()[ "Plating" ];

        EntityUid plainGrid = default;
        EntityUid pirateGrid = default;
        EntityUid securityGrid = default;
        EntityUid adventurerGrid = default;
        EntityUid lodgeGrid = default;
        EntityUid tradeGrid = default;

        await server.WaitPost(() =>
        {
            var worldX = 0f;
            EntityUid MakeGrid()
            {
                var grid = mapSystem.CreateGridEntity(map.MapId);
                mapSystem.SetTile(grid.Owner, grid.Comp, Vector2i.Zero, new Tile(tileDef.TileId));
                server.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, new Vector2(worldX, 0f));
                worldX += 20f;
                return grid.Owner;
            }

            plainGrid = MakeGrid();

            pirateGrid = MakeGrid();
            entMan.AddComponent<PirateOutpostComponent>(pirateGrid);

            securityGrid = MakeGrid();
            entMan.AddComponent<SecurityOutpostComponent>(securityGrid);

            adventurerGrid = MakeGrid();
            entMan.AddComponent<AdventurerOutpostComponent>(adventurerGrid);
            entMan.AddComponent<LateJoinOutpostComponent>(adventurerGrid);

            lodgeGrid = MakeGrid();
            entMan.AddComponent<LateJoinOutpostComponent>(lodgeGrid);

            tradeGrid = MakeGrid();
            entMan.AddComponent<TradeStationComponent>(tradeGrid);
        });

        await server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human");
            EntityUid Spawn(string job, EntityUid grid) =>
                spawning.SpawnPlayerMob(new EntityCoordinates(grid, 0.5f, 0.5f), job, profile, station: null);

            void AssertChannel(string job, EntityUid grid, string? expected)
            {
                var mob = Spawn(job, grid);
                var picked = ticker.GetFactionArrivalChannel(EntityUid.Invalid, mob, job, out var channel);
                if (expected == null)
                {
                    Assert.That(picked, Is.False, $"{job} must keep the station-wide arrival announcement");
                    return;
                }

                Assert.That(picked, Is.True, $"{job} must use a faction arrival channel");
                Assert.That(channel.Id, Is.EqualTo(expected), $"{job} arrival channel");
            }

            // Pirates always use Freelance, with or without a pirate outpost grid.
            AssertChannel("NFPirate", plainGrid, "Freelance");
            AssertChannel("NFPirateCaptain", pirateGrid, "Freelance");
            AssertChannel("Passenger", pirateGrid, "Freelance");

            // Typan jobs and Typan faction markers use the Typan channel.
            AssertChannel("TypanPatrol", plainGrid, "Typan");
            var factionMob = Spawn("Passenger", plainGrid);
            entMan.EnsureComponent<TypanWarFactionComponent>(factionMob).Side = TypanWarSide.Typan;
            Assert.That(ticker.GetFactionArrivalChannel(EntityUid.Invalid, factionMob, "Passenger", out var factionChannel), Is.True);
            Assert.That(factionChannel.Id, Is.EqualTo("Typan"));

            var typanStation = entMan.SpawnEntity(null, new EntityCoordinates(plainGrid, 0.5f, 0.5f));
            entMan.EnsureComponent<TypanStationComponent>(typanStation);
            var stationMob = Spawn("Passenger", plainGrid);
            Assert.That(ticker.GetFactionArrivalChannel(typanStation, stationMob, "Passenger", out var stationChannel), Is.True);
            Assert.That(stationChannel.Id, Is.EqualTo("Typan"));

            // Security outpost staff use Security while station security keeps the station announcement.
            AssertChannel("SecurityOfficer", securityGrid, "Security");
            AssertChannel("SecurityCadet", securityGrid, "Security");
            AssertChannel("SecurityOfficer", plainGrid, null);
            AssertChannel("StationEngineer", plainGrid, null);
            AssertChannel("Passenger", plainGrid, null);

            // Other outposts use the non-Common channel of the arriving headset, otherwise they fall back.
            AssertChannel("AdventurerGuildMaster", adventurerGrid, "Command");
            AssertChannel("CivilianPilot", adventurerGrid, null);
            AssertChannel("AdventurerGuildMaster", lodgeGrid, "Command");
            AssertChannel("AdventurerGuildMaster", tradeGrid, "Command");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FactionArrivalFilterIncludesOnlyChannelListeners()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var spawning = server.System<StationSpawningSystem>();
        var ticker = server.System<GameTicker>();
        var playerMan = server.ResolveDependency<ISharedPlayerManager>();

        var arriving = await server.AddDummySession("FactionArrivalTestArriving");
        var freelanceSession = await server.AddDummySession("FactionArrivalTestFreelance");
        var securitySession = await server.AddDummySession("FactionArrivalTestSecurity");
        var typanSession = await server.AddDummySession("FactionArrivalTestTypan");
        var commonSession = await server.AddDummySession("FactionArrivalTestCommon");
        await server.WaitIdleAsync();

        await server.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.RandomWithSpecies("Human");
            var freelance = spawning.SpawnPlayerMob(map.GridCoords, "NFPirate", profile, station: null);
            var security = spawning.SpawnPlayerMob(map.GridCoords, "SecurityOfficer", profile, station: null);
            var typan = spawning.SpawnPlayerMob(map.GridCoords, "TypanPatrol", profile, station: null);
            var common = spawning.SpawnPlayerMob(map.GridCoords, "Passenger", profile, station: null);

            playerMan.SetAttachedEntity(freelanceSession, freelance);
            playerMan.SetAttachedEntity(securitySession, security);
            playerMan.SetAttachedEntity(typanSession, typan);
            playerMan.SetAttachedEntity(commonSession, common);
        });

        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            var expected = new HashSet<ICommonSession> { arriving, freelanceSession };
            Assert.That(ticker.BuildFactionArrivalFilter("Freelance", arriving).Recipients, Is.EquivalentTo(expected),
                "Freelance arrivals must reach only Freelance listeners and the arriving player");

            expected = new HashSet<ICommonSession> { arriving, securitySession };
            Assert.That(ticker.BuildFactionArrivalFilter("Security", arriving).Recipients, Is.EquivalentTo(expected),
                "Security arrivals must reach only Security listeners and the arriving player");

            expected = new HashSet<ICommonSession> { arriving, typanSession };
            Assert.That(ticker.BuildFactionArrivalFilter("Typan", arriving).Recipients, Is.EquivalentTo(expected),
                "Typan arrivals must reach only Typan listeners and the arriving player");
        });

        await pair.CleanReturnAsync();
    }
}
