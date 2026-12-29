// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Server.Shuttles.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class LowPopSectorTest
{
    [Test]
    public void ProgressionThresholdsAreGradualAndMonotonic()
    {
        foreach (var group in new[] { "adventurer_trade", "trade", "mining", "expedition_lodge", "ruins", "security_outpost" })
        {
            var unlocked = false;
            for (var online = 0; online <= 60; online++)
            {
                var now = LowPopSectorSystem.IsGroupUnlocked(group, online);
                Assert.That(!unlocked || now, Is.True, $"{group} re-locked at {online}");
                unlocked |= now;
            }
            Assert.That(LowPopSectorSystem.IsGroupUnlocked(group, 25), Is.False, group);
            Assert.That(LowPopSectorSystem.IsGroupUnlocked(group, LowPopSectorSystem.TypanMinOnline), Is.True, group);
        }

        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("Passenger"), Is.EqualTo(26));
        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("AdventurerGuildMaster"), Is.EqualTo(26));
        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("CivilianPilot"), Is.EqualTo(28));
        Assert.That(LowPopSectorSystem.GetWrecksScale(25), Is.LessThan(LowPopSectorSystem.GetWrecksScale(26)));
        Assert.That(LowPopSectorSystem.GetWrecksScale(29), Is.EqualTo(1f));
    }

    [Test]
    public async Task LowOnlineRoundSpawnsOnlyStationAndCoveWithShield()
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
            server.CfgMan.SetCVar(CCVars.GameMap, "MiniBox");
            server.CfgMan.SetCVar(CCVars.GridFill, true);
            server.CfgMan.SetCVar(MiniCCVars.AdditionalMapsEnabled, true);
            server.CfgMan.SetCVar(MiniCCVars.LowPopSectorEnabled, true);
            ticker.SetGamePreset("Sandbox");
            ticker.ClearGameRules();
            ticker.ToggleReadyAll(true);
            ticker.StartRound(force: true);
        });

        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound, maxTicks: 600);
        var ntStation = Robust.Shared.GameObjects.EntityUid.Invalid;
        await server.WaitAssertion(() =>
        {
            var sector = server.System<SectorExpeditionSystem>();
            var stations = server.System<StationSystem>();
            var jobs = server.System<StationJobsSystem>();
            Assert.That(sector.IsSectorActive, Is.True, "NT sector layout must still apply without Typan");
            Assert.That(sector.HasTypanStation(), Is.False, "Typan must not spawn at low online");
            Assert.That(sector.TryGetNtStation(out var foundStation), Is.True);
            ntStation = foundStation;
            var ntGrid = stations.GetLargestGrid((ntStation, server.EntMan.GetComponent<StationDataComponent>(ntStation)));
            Assert.That(ntGrid, Is.Not.Null);
            var shield = server.EntMan.GetComponent<SectorDeflectorComponent>(ntGrid!.Value);
            Assert.That(shield.Radius, Is.GreaterThan(0f), "NT deflector shield must have bounds");

            Assert.That(jobs.GetJobs(ntStation)["Passenger"], Is.EqualTo(0));
            Assert.That(jobs.GetJobs(ntStation)["CivilianPilot"], Is.EqualTo(0));
            Assert.That(jobs.GetJobs(ntStation)["AdventurerGuildMaster"], Is.EqualTo(0));

            Assert.That(Count<PirateOutpostComponent>(server.EntMan), Is.EqualTo(1));
            Assert.That(Count<TradeStationComponent>(server.EntMan), Is.Zero);
            Assert.That(Count<AdventurerOutpostComponent>(server.EntMan), Is.Zero);
            Assert.That(Count<SecurityOutpostComponent>(server.EntMan), Is.Zero);

            var lowPop = server.System<LowPopSectorSystem>();
            var console = new ShipyardConsoleComponent();
            Assert.That(lowPop.IsShipyardRestricted(console, "SecurityOfficer"), Is.True);
            Assert.That(lowPop.IsShipyardRestricted(console, "SalvageSpecialist"), Is.False);
        });

        await server.WaitPost(() =>
        {
            Assert.That(server.System<ShuttleSystem>().SpawnNamedGridSpawnGroup(ntStation, "trade"), Is.EqualTo(1));
            server.System<SectorExpeditionSystem>().RefreshNtSectorGrids(ntStation);
        });
        await server.WaitAssertion(() => Assert.That(Count<TradeStationComponent>(server.EntMan), Is.EqualTo(1)));

        await server.WaitPost(() => ticker.RestartRound());
        await pair.CleanReturnAsync();
    }

    private static int Count<T>(Robust.Shared.GameObjects.IEntityManager entMan) where T : Robust.Shared.GameObjects.IComponent
    {
        var count = 0;
        foreach (var _ in entMan.EntityQueryEnumerator<T>())
            count++;
        return count;
    }
}
