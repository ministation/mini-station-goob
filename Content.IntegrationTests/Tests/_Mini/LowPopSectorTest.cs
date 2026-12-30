// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class LowPopSectorTest
{
    [Test]
    public void PreRoundThresholdsMatchSpecification()
    {
        foreach (var group in new[] { "adventurer_trade", "trade", "mining", "expedition_lodge", "ruins", "security_outpost" })
        {
            Assert.That(LowPopSectorSystem.IsGroupUnlocked(group, 25), Is.False, group);
            Assert.That(LowPopSectorSystem.IsGroupUnlocked(group, LowPopSectorSystem.TypanMinOnline), Is.True, group);
        }

        Assert.That(LowPopSectorSystem.TypanMinOnline, Is.EqualTo(30));
        Assert.That(LowPopSectorSystem.IsGroupUnlocked("adventurer_trade", 26), Is.True);
        Assert.That(LowPopSectorSystem.IsGroupUnlocked("trade", 26), Is.False);
        Assert.That(LowPopSectorSystem.IsGroupUnlocked("trade", 27), Is.True);
        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("AdventurerGuildMaster"), Is.EqualTo(26));
        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("Passenger"), Is.EqualTo(26));
        Assert.That(LowPopSectorSystem.GetJobUnlockOnline("CivilianPilot"), Is.EqualTo(28));
        Assert.That(LowPopSectorSystem.IsGroupUnlocked("security_outpost", 28), Is.False);
        Assert.That(LowPopSectorSystem.IsGroupUnlocked("security_outpost", 29), Is.True);
        Assert.That(LowPopSectorSystem.GetWrecksScale(25), Is.LessThan(LowPopSectorSystem.GetWrecksScale(26)));
        Assert.That(LowPopSectorSystem.GetWrecksScale(29), Is.EqualTo(1f));
        Assert.That(LowPopSectorSystem.IsLowPopOnline(25), Is.True);
        Assert.That(LowPopSectorSystem.IsLowPopOnline(26), Is.False);
        Assert.That(CCVars.EmergencyShuttleLowPopAutoCallTime.DefaultValue, Is.EqualTo(120));
        Assert.That(CCVars.EmergencyShuttleAutoCallTime.DefaultValue, Is.EqualTo(240));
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
        await server.WaitAssertion(() =>
        {
            AssertLowOnlineLayout(server.EntMan);
        });

        await pair.RunTicksSync(20);
        await server.WaitAssertion(() => AssertLowOnlineLayout(server.EntMan));

        var uplinks = new System.Collections.Generic.List<Robust.Shared.GameObjects.EntityUid>();
        await server.WaitPost(() =>
        {
            EntityUid gridUid = EntityUid.Invalid;
            var grids = server.EntMan.EntityQueryEnumerator<Robust.Shared.Map.Components.MapGridComponent, StationMemberComponent>();
            while (grids.MoveNext(out var g, out _, out _))
            {
                if (!server.EntMan.HasComponent<PirateOutpostComponent>(g)) { gridUid = g; break; }
            }
            Assert.That(gridUid, Is.Not.EqualTo(EntityUid.Invalid));
            var coords = new Robust.Shared.Map.EntityCoordinates(gridUid, 1.5f, 1.5f);
            foreach (var proto in new[] { "BaseSecurityUplinkRadioSheriff", "BaseSecurityUplinkRadioOfficer", "BaseSecurityUplinkRadioCadet", "BaseSecurityUplinkRadioWardenHelper" })
                uplinks.Add(server.EntMan.SpawnEntity(proto, coords));
        });
        await server.WaitPost(() => server.System<LowPopSectorSystem>().ApplyLowPopUplinkBalances());
        await server.WaitAssertion(() =>
        {
            Assert.That(uplinks, Has.Count.EqualTo(4));
            foreach (var uid in uplinks)
                Assert.That(server.EntMan.GetComponent<Content.Shared.Store.Components.StoreComponent>(uid)
                    .Balance["FrontierUplinkCoin"].Float(), Is.EqualTo(5f), $"Low-pop uplink balance on {uid}");
        });

        // Low-pop rounds auto-call evacuation at 2 hours; other rounds keep the normal 4-hour timer.
        var roundEnd = server.System<Content.Server.RoundEnd.RoundEndSystem>();
        var timing = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleAutoCallTime, 240);
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleLowPopAutoCallTime, 120);
            server.CfgMan.SetCVar(MiniCCVars.LowPopSectorEnabled, false);
            roundEnd.AutoCallStartTime = timing.CurTime - TimeSpan.FromMinutes(121);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Null, "121 minutes must not auto-call evac outside low-pop rules"));

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(MiniCCVars.LowPopSectorEnabled, true);
            roundEnd.AutoCallStartTime = timing.CurTime - TimeSpan.FromMinutes(121);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Not.Null, "121 minutes must auto-call evac in a low-pop round"));

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleAutoCallTime, CCVars.EmergencyShuttleAutoCallTime.DefaultValue);
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleLowPopAutoCallTime, CCVars.EmergencyShuttleLowPopAutoCallTime.DefaultValue);
            ticker.RestartRound();
        });
        await pair.CleanReturnAsync();
    }

    private static void AssertLowOnlineLayout(Robust.Shared.GameObjects.IEntityManager entMan)
    {
        var sector = entMan.EntitySysManager.GetEntitySystem<SectorExpeditionSystem>();
        var stations = entMan.EntitySysManager.GetEntitySystem<StationSystem>();
        var jobs = entMan.EntitySysManager.GetEntitySystem<StationJobsSystem>();
        var lowPop = entMan.EntitySysManager.GetEntitySystem<LowPopSectorSystem>();
        var console = new ShipyardConsoleComponent();
        Assert.That(lowPop.RoundOnline, Is.LessThanOrEqualTo(25));
        Assert.That(lowPop.IsLowPopRound, Is.True);
        Assert.That(lowPop.IsShipyardRestricted(console, "SecurityOfficer"), Is.True);
        Assert.That(lowPop.IsShipyardRestricted(console, "SalvageSpecialist"), Is.False);
        var ntStation = Robust.Shared.GameObjects.EntityUid.Invalid;
        var query = entMan.EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!jobs.GetJobs(uid).ContainsKey("Passenger")) continue;
            ntStation = uid;
        }

        Assert.That(ntStation, Is.Not.EqualTo(Robust.Shared.GameObjects.EntityUid.Invalid));
        Assert.That(sector.IsSectorActive, Is.True, "NT sector layout must still apply without Typan");
        var ntGrid = stations.GetLargestGrid((ntStation, entMan.GetComponent<StationDataComponent>(ntStation)));
        Assert.That(ntGrid, Is.Not.Null);
        Assert.That(entMan.GetComponent<SectorDeflectorComponent>(ntGrid!.Value).Radius, Is.GreaterThan(0f));
        Assert.That(jobs.GetJobs(ntStation)["Passenger"], Is.EqualTo(0));
        Assert.That(jobs.GetJobs(ntStation)["CivilianPilot"], Is.EqualTo(0));
        Assert.That(jobs.GetJobs(ntStation)["AdventurerGuildMaster"], Is.EqualTo(0));
        Assert.That(Count<PirateOutpostComponent>(entMan), Is.EqualTo(1));
        Assert.That(Count<TradeStationComponent>(entMan), Is.Zero);
        Assert.That(Count<AdventurerOutpostComponent>(entMan), Is.Zero);
        Assert.That(Count<SecurityOutpostComponent>(entMan), Is.Zero);
    }

    private static int Count<T>(Robust.Shared.GameObjects.IEntityManager entMan) where T : Robust.Shared.GameObjects.IComponent
    {
        var count = 0;
        foreach (var _ in entMan.EntityQueryEnumerator<T>())
            count++;
        return count;
    }
}
