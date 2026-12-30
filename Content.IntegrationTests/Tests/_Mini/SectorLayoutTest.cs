// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.TypanWar;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._Mini.MiniCCVars;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SectorLayoutTest
{
    [Test]
    public async Task LowOnlineRoundSpawnsFullSector()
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
            ticker.SetGamePreset("Sandbox");
            ticker.ClearGameRules();
            ticker.ToggleReadyAll(true);
            ticker.StartRound(force: true);
        });

        await PoolManager.WaitUntil(server, () => ticker.RunLevel == GameRunLevel.InRound, maxTicks: 600);
        await server.WaitAssertion(() => AssertFullSector(server.EntMan));

        var roundEnd = server.System<RoundEndSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleAutoCallTime, 240);
            roundEnd.AutoCallStartTime = timing.CurTime - TimeSpan.FromMinutes(121);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Null, "no 2-hour low-pop auto-call"));

        await server.WaitPost(() =>
        {
            roundEnd.AutoCallStartTime = timing.CurTime - TimeSpan.FromMinutes(241);
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
            Assert.That(roundEnd.ExpectedCountdownEnd, Is.Not.Null, "standard auto-call timer still works"));

        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.EmergencyShuttleAutoCallTime, CCVars.EmergencyShuttleAutoCallTime.DefaultValue);
            ticker.RestartRound();
        });
        await pair.CleanReturnAsync();
    }

    private static void AssertFullSector(IEntityManager entMan)
    {
        var sector = entMan.EntitySysManager.GetEntitySystem<SectorExpeditionSystem>();
        var stations = entMan.EntitySysManager.GetEntitySystem<StationSystem>();
        var jobs = entMan.EntitySysManager.GetEntitySystem<StationJobsSystem>();
        Assert.That(sector.IsSectorActive, Is.True, "NT and Typan/Aspid layout must merge");

        var ntStation = EntityUid.Invalid;
        var query = entMan.EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (jobs.GetJobs(uid).ContainsKey("Passenger"))
                ntStation = uid;
        }

        Assert.That(ntStation, Is.Not.EqualTo(EntityUid.Invalid));
        Assert.That(stations.GetLargestGrid((ntStation, entMan.GetComponent<StationDataComponent>(ntStation))), Is.Not.Null);
        var ntJobs = jobs.GetJobs(ntStation);
        Assert.That(ntJobs["Passenger"], Is.Null, "Passenger slots stay unlimited (null), not locked to 0");
        Assert.That(ntJobs["CivilianPilot"], Is.EqualTo(5));
        Assert.That(ntJobs["AdventurerGuildMaster"], Is.EqualTo(1));

        var hasTypanShield = false;
        var shields = entMan.EntityQueryEnumerator<SectorDeflectorComponent>();
        while (shields.MoveNext(out _, out var shield))
        {
            if (shield.Typan && shield.Radius > 0f)
                hasTypanShield = true;
        }

        Assert.That(hasTypanShield, Is.True, "second station deflector must be active");
        Assert.That(Count<PirateOutpostComponent>(entMan), Is.EqualTo(1));
        Assert.That(Count<TradeStationComponent>(entMan), Is.GreaterThanOrEqualTo(1));
        Assert.That(Count<AdventurerOutpostComponent>(entMan), Is.GreaterThanOrEqualTo(1));
        Assert.That(Count<SecurityOutpostComponent>(entMan), Is.GreaterThanOrEqualTo(1));
    }

    private static int Count<T>(IEntityManager entMan) where T : IComponent
    {
        var count = 0;
        foreach (var _ in entMan.EntityQueryEnumerator<T>())
            count++;
        return count;
    }
}
