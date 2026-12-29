// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading.Tasks;
using Content.Client._Mini.Locations;
using Content.IntegrationTests.Pair;
using Content.Server._Mini.SecurityBounty;
using Content.Server._Mini.TypanWar;
using Content.Server.Cuffs;
using Content.Server.Database;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.SecurityBounty;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class SecurityBountyBoardTest
{
    [TestCase(false, 100_000, 500_000)]
    [TestCase(true, 50, 200)]
    public void SecurityBountyBoardWealthThresholds(bool telecrystals, int affluent, int rich)
    {
        Assert.That(SecurityBountyEntry.WealthForBalance(affluent - 1, telecrystals), Is.EqualTo(SecurityBountyWealth.Modest));
        Assert.That(SecurityBountyEntry.WealthForBalance(affluent, telecrystals), Is.EqualTo(SecurityBountyWealth.Affluent));
        Assert.That(SecurityBountyEntry.WealthForBalance(rich - 1, telecrystals), Is.EqualTo(SecurityBountyWealth.Affluent));
        Assert.That(SecurityBountyEntry.WealthForBalance(rich, telecrystals), Is.EqualTo(SecurityBountyWealth.Rich));
    }

    [TestCase("NFPirate", 0, "NFPirateCaptain", 4, false, 96_000, SecurityBountyWealth.Affluent)]
    [TestCase("NFPirateCaptain", 4, "NFPirateFirstMate", 2, false, 496_000, SecurityBountyWealth.Rich)]
    [TestCase("TypanPatrol", 2, "TypanCommander", 4, true, 200, SecurityBountyWealth.Rich)]
    [TestCase("TypanCommander", 4, "TypanMedic", 0, true, 50, SecurityBountyWealth.Affluent)]
    public async Task SecurityBountyBoardPaysOnceForCuffedTarget(
        string job, int roleBonus, string newJob, int newRoleBonus,
        bool telecrystals, int deposit, SecurityBountyWealth wealth)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var user = pair.Player!.UserId;
        var db = server.ResolveDependency<IServerDbManager>();
        Task check = null!;
        await server.WaitPost(() => check = CheckAsync());
        await PoolManager.WaitUntil(server, () => check.IsCompleted);
        await check;
        await pair.CleanReturnAsync();

        async Task CheckAsync()
        {
            entMan.EnsureComponent<SectorStationSideComponent>(map.Grid.Owner).Side = TypanWarSide.Nanotrasen;
            var deflector = server.System<SectorDeflectorSystem>();
            var stationShield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, stationShield);
            Assert.That(await db.ChangePayrollBalance(user.UserId, telecrystals, deposit), Is.Not.Null);
            var suspect = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var minds = server.System<MindSystem>();
            var mind = minds.CreateMind(user);
            minds.TransferTo(mind.Owner, suspect, mind: mind);
            server.System<RoleSystem>().MindAddJobRole(mind.Owner, jobPrototype: job);

            var bounties = server.System<SecurityBountySystem>();
            var warrant = bounties.GetSecurityBountyTargets().Single(t => t.MindId == mind.Owner);
            var profile = await bounties.GetSecurityBountyProfileAsync(warrant);
            Assert.That(profile.Wealth, Is.EqualTo(wealth));
            Assert.That(warrant.RoleBonus, Is.EqualTo(roleBonus));
            var reward = SecurityBountyEntry.RewardFor(profile.Difficulty, profile.Wealth, warrant.RoleBonus);
            Assert.That(reward, Is.EqualTo(SecurityBountyEntry.BaseReward(profile.Difficulty)
                + SecurityBountyEntry.WealthBonus(wealth) + roleBonus));
            Assert.That(reward, Is.InRange(4, 18));

            Assert.That(await db.ChangePayrollBalance(user.UserId, telecrystals, -deposit), Is.Not.Null);
            var timing = server.ResolveDependency<IGameTiming>();
            var transform = server.System<SharedTransformSystem>();
            transform.SetWorldPosition(suspect, new Vector2(SectorStationSideComponent.ShuttleDetectionRange + 100f, 0f));
            Assert.That(bounties.TryResolveSecurityBountyTarget(warrant.Id, out _), Is.True,
                "a suspect who left the wanted zone stays wanted for 15 minutes");
            ExpireSecurityBountyWarrant(timing, bounties, mind.Owner);
            Assert.That(bounties.TryResolveSecurityBountyTarget(warrant.Id, out _), Is.False,
                "the warrant expires after the wanted duration");
            transform.SetCoordinates(suspect, map.GridCoords);
            Assert.That(bounties.TryResolveSecurityBountyTarget(warrant.Id, out var returned), Is.True);
            Assert.That(await bounties.GetSecurityBountyProfileAsync(returned), Is.EqualTo(profile));

            var before = Payout(entMan);
            var expected = profile.Currency switch
            {
                SecurityBountyCurrency.UplinkTokens => (before.Coins + reward, before.Credits),
                SecurityBountyCurrency.Credits => (before.Coins, before.Credits + reward * 1000),
                _ => throw new AssertionException($"Unexpected bounty currency: {profile.Currency}"),
            };
            var board = entMan.SpawnEntity("MiniSecurityBountyBoard", map.GridCoords);
            var officer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(null).Owner, officer);
            entMan.EnsureComponent<AccessComponent>(officer);
            server.System<SharedAccessSystem>().SetAccessToJob(officer, server.ProtoMan.Index<JobPrototype>("SecurityOfficer"), extended: false);
            Assert.That(await bounties.TryRedeemSecurityBountyAsync(board, officer, warrant.Id), Is.False, "Not cuffed");

            PinpointerComponent WantedPointer() => entMan.EntityQuery<PinpointerComponent>().Single(p =>
                entMan.GetComponent<MetaDataComponent>(p.Owner).EntityPrototype?.ID == "PinpointerSecurityWanted");
            Assert.That(await bounties.TrySelectSecurityBountyAsync(board, officer, warrant.Id), Is.True);
            var pointer = WantedPointer();
            Assert.That(await bounties.TrySelectSecurityBountyAsync(board, officer, warrant.Id), Is.False);
            Assert.That(WantedPointer(), Is.SameAs(pointer));
            Assert.That(pointer.Targets, Does.Contain(suspect));
            Assert.That(pointer.CanRetarget, Is.False);
            Assert.That(pointer.IsActive, Is.True);

            var cuffs = entMan.SpawnEntity("Handcuffs", map.GridCoords);
            Assert.That(server.System<CuffableSystem>().TryAddNewCuffs(suspect, officer, cuffs), Is.True);
            var civilian = entMan.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(await bounties.TryRedeemSecurityBountyAsync(board, civilian, warrant.Id), Is.False, "No access");
            Assert.That(Payout(entMan), Is.EqualTo(before));

            Assert.That(await bounties.TryRedeemSecurityBountyAsync(board, officer, warrant.Id), Is.True);
            Assert.That(bounties.IsSecurityBountyPaid(mind.Owner), Is.True);
            Assert.That(Payout(entMan), Is.EqualTo(expected));
            var otherBoard = entMan.SpawnEntity("MiniSecurityBountyBoard", map.GridCoords);
            Assert.That(await bounties.TryRedeemSecurityBountyAsync(otherBoard, officer, warrant.Id), Is.False);

            server.System<RoleSystem>().MindAddJobRole(mind.Owner, jobPrototype: newJob);
            var updated = bounties.GetSecurityBountyTargets().Single(t => t.MindId == mind.Owner);
            Assert.That(updated.Id, Is.Not.EqualTo(warrant.Id));
            Assert.That(updated.RoleBonus, Is.EqualTo(newRoleBonus));
            Assert.That(await bounties.GetSecurityBountyProfileAsync(updated), Is.EqualTo(profile));
            Assert.That(await bounties.TryRedeemSecurityBountyAsync(otherBoard, officer, updated.Id), Is.False);
            Assert.That(Payout(entMan), Is.EqualTo(expected));
        }
    }

    [Test]
    public async Task SecurityBountyBoardPaysForDeadCuffedTarget()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        Task check = null!;
        await server.WaitPost(() => check = CheckAsync());
        await PoolManager.WaitUntil(server, () => check.IsCompleted);
        await check;
        await pair.CleanReturnAsync();

        async Task CheckAsync()
        {
            entMan.EnsureComponent<SectorStationSideComponent>(map.Grid.Owner).Side = TypanWarSide.Nanotrasen;
            var deflector = server.System<SectorDeflectorSystem>();
            var stationShield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, stationShield);
            var suspect = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var minds = server.System<MindSystem>();
            var suspectMind = minds.CreateMind(null);
            minds.TransferTo(suspectMind.Owner, suspect, mind: suspectMind);
            server.System<RoleSystem>().MindAddJobRole(suspectMind.Owner, jobPrototype: "NFPirate");

            var bounties = server.System<SecurityBountySystem>();
            var warrant = bounties.GetSecurityBountyTargets().Single(t => t.MindId == suspectMind.Owner);
            var profile = await bounties.GetSecurityBountyProfileAsync(warrant);
            var reward = SecurityBountyEntry.RewardFor(profile.Difficulty, profile.Wealth, warrant.RoleBonus);

            var board = entMan.SpawnEntity("MiniSecurityBountyBoard", map.GridCoords);
            var officer = entMan.SpawnEntity("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(null).Owner, officer);
            entMan.EnsureComponent<AccessComponent>(officer);
            server.System<SharedAccessSystem>().SetAccessToJob(officer, server.ProtoMan.Index<JobPrototype>("SecurityOfficer"), extended: false);

            // A dead suspect stays on the wanted list; handcuffs are still required before turn-in.
            server.System<MobStateSystem>().ChangeMobState(suspect, MobState.Dead);
            Assert.That(entMan.GetComponent<MobStateComponent>(suspect).CurrentState, Is.EqualTo(MobState.Dead));
            Assert.That(bounties.GetSecurityBountyTargets().Any(t => t.MindId == suspectMind.Owner), Is.True);
            Assert.That(bounties.TryResolveSecurityBountyTarget(warrant.Id, out _), Is.True);

            var before = Payout(entMan);
            Assert.That(await bounties.TryRedeemSecurityBountyAsync(board, officer, warrant.Id), Is.False, "Dead but not cuffed");
            Assert.That(Payout(entMan), Is.EqualTo(before));

            var cuffs = entMan.SpawnEntity("Handcuffs", map.GridCoords);
            Assert.That(server.System<CuffableSystem>().TryAddNewCuffs(suspect, officer, cuffs), Is.True, "target must be cuffable");

            var expected = profile.Currency switch
            {
                SecurityBountyCurrency.UplinkTokens => (before.Coins + reward, before.Credits),
                SecurityBountyCurrency.Credits => (before.Coins, before.Credits + reward * 1000),
                _ => throw new AssertionException($"Unexpected bounty currency: {profile.Currency}"),
            };

            Assert.That(await bounties.TryRedeemSecurityBountyAsync(board, officer, warrant.Id), Is.True);
            Assert.That(bounties.IsSecurityBountyPaid(suspectMind.Owner), Is.True);
            Assert.That(Payout(entMan), Is.EqualTo(expected));
        }
    }

    private static (int Coins, int Credits) Payout(IEntityManager entMan)
    {
        var coins = 0;
        var credits = 0;
        var query = entMan.EntityQueryEnumerator<StackComponent>();
        while (query.MoveNext(out _, out var stack))
        {
            if (stack.StackTypeId.Id == "FrontierUplinkCoin")
                coins += stack.Count;
            else if (stack.StackTypeId.Id == "Credit")
                credits += stack.Count;
        }
        return (coins, credits);
    }

    [Test]
    public async Task HomeFactionRolesAreNotWanted()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var zones = server.System<SectorZoneSystem>();
        var minds = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var bounties = server.System<SecurityBountySystem>();
        EntityUid pirateMind = default;
        EntityUid typanMind = default;
        EntityUid pirate = default;
        EntityUid typan = default;

        await server.WaitPost(() =>
        {
            var coveEntity = maps.CreateGridEntity(map.MapId);
            var typanEntity = maps.CreateGridEntity(map.MapId);
            var cove = coveEntity.Owner;
            var typanGrid = typanEntity.Owner;
            maps.SetTile(coveEntity, Vector2i.Zero, map.Tile.Tile);
            maps.SetTile(typanEntity, Vector2i.Zero, map.Tile.Tile);
            xform.SetWorldPosition(typanGrid, new System.Numerics.Vector2(100f, 0f));
            entMan.EnsureComponent<PirateOutpostComponent>(cove);
            var side = entMan.EnsureComponent<SectorStationSideComponent>(typanGrid);
            side.Side = TypanWarSide.Typan;
            side.HideOnRadar = true;

            var coveShield = entMan.AddComponent<SectorDeflectorComponent>(cove);
            coveShield.Outpost = true;
            coveShield.Pirate = true;
            deflector.RefreshBounds(cove, coveShield);
            var typanShield = entMan.AddComponent<SectorDeflectorComponent>(typanGrid);
            typanShield.Outpost = true;
            typanShield.Typan = true;
            deflector.RefreshBounds(typanGrid, typanShield);

            pirate = entMan.SpawnEntity("MobHuman", new EntityCoordinates(cove, 0.5f, 0.5f));
            var pirateMindEnt = minds.CreateMind(null);
            pirateMind = pirateMindEnt.Owner;
            minds.TransferTo(pirateMind, pirate, mind: pirateMindEnt);
            roles.MindAddJobRole(pirateMind, jobPrototype: "NFPirate");

            typan = entMan.SpawnEntity("MobHuman", new EntityCoordinates(typanGrid, 0.5f, 0.5f));
            var typanMindEnt = minds.CreateMind(null);
            typanMind = typanMindEnt.Owner;
            minds.TransferTo(typanMind, typan, mind: typanMindEnt);
            roles.MindAddJobRole(typanMind, jobPrototype: "TypanPatrol");
        });

        await server.WaitRunTicks(5);

        await server.WaitAssertion(() =>
        {
            Assert.That(zones.GetZone(pirate), Is.EqualTo(SectorZoneKind.Special),
                "a pirate at the pirate cove is in the special zone");
            Assert.That(zones.GetZone(typan), Is.EqualTo(SectorZoneKind.Special),
                "a Taipan at the Taipan station is in the special zone");

            var targets = bounties.GetSecurityBountyTargets();
            Assert.That(targets.Any(t => t.MindId == pirateMind), Is.False, "pirate at home must not be wanted");
            Assert.That(targets.Any(t => t.MindId == typanMind), Is.False, "taipan at home must not be wanted");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SectorGrayAndGreenZonesGateSecurityBounties()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var xform = server.System<SharedTransformSystem>();
        var deflector = server.System<SectorDeflectorSystem>();
        var zones = server.System<SectorZoneSystem>();
        var minds = server.System<MindSystem>();
        var roles = server.System<RoleSystem>();
        var bounties = server.System<SecurityBountySystem>();
        var captions = client.System<LocationCaptionSystem>();
        var timing = server.ResolveDependency<IGameTiming>();
        EntityUid pirateMind = default;
        EntityUid typanMind = default;
        EntityUid pirate = default;
        EntityUid typan = default;
        var stationCenter = Vector2.Zero;
        var grayOffset = new Vector2(SectorStationSideComponent.ShuttleDetectionRange - 100f, 0f);
        var redOffset = new Vector2(SectorStationSideComponent.ShuttleDetectionRange + 100f, 0f);

        await server.WaitPost(() =>
        {
            entMan.EnsureComponent<SectorStationSideComponent>(map.Grid.Owner).Side = TypanWarSide.Nanotrasen;
            var shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid.Owner);
            deflector.RefreshBounds(map.Grid.Owner, shield);
            stationCenter = Vector2.Transform(shield.Center, xform.GetWorldMatrix(map.Grid.Owner));

            // Both start in red space, so neither has ever been in a wanted zone.
            pirate = entMan.SpawnEntity("MobHuman", new MapCoordinates(stationCenter + redOffset, map.MapId));
            var pirateMindEnt = minds.CreateMind(pair.Player!.UserId);
            pirateMind = pirateMindEnt.Owner;
            minds.TransferTo(pirateMind, pirate, mind: pirateMindEnt);
            roles.MindAddJobRole(pirateMind, jobPrototype: "NFPirate");

            typan = entMan.SpawnEntity("MobHuman", new MapCoordinates(stationCenter - redOffset, map.MapId));
            var typanMindEnt = minds.CreateMind(null);
            typanMind = typanMindEnt.Owner;
            minds.TransferTo(typanMind, typan, mind: typanMindEnt);
            roles.MindAddJobRole(typanMind, jobPrototype: "TypanPatrol");
        });
        await server.WaitPost(() => server.PlayerMan.SetAttachedEntity(pair.Player!, pirate, true));

        await server.WaitRunTicks(5);
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            bool Wanted(EntityUid mind) => bounties.GetSecurityBountyTargets().Any(t => t.MindId == mind);

            Assert.That(SecurityBountySystem.WantedDuration, Is.EqualTo(TimeSpan.FromMinutes(15)),
                "the wanted timer must last 15 minutes");
            Assert.That(zones.GetZone(pirate), Is.EqualTo(SectorZoneKind.Red));
            Assert.That(zones.GetZone(typan), Is.EqualTo(SectorZoneKind.Red));
            Assert.That(Wanted(pirateMind), Is.False, "a pirate who never entered a wanted zone must not be wanted");
            Assert.That(Wanted(typanMind), Is.False, "a Taipan who never entered a wanted zone must not be wanted");
            Assert.That(bounties.WantedWarningSoundCount, Is.Zero, "no warning sound before entering a wanted zone");

            // Move the pirate into the gray zone; the periodic scan records the visit without an open board.
            xform.SetWorldPosition(pirate, stationCenter + grayOffset);
            Assert.That(zones.GetZone(pirate), Is.EqualTo(SectorZoneKind.Gray));
        });

        // Let the 1 second periodic scan notice the pirate in the gray zone.
        await WaitWantedCaption(pair, captions, true);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WantedWarningActive, Is.True,
                "entering the gray zone must show the wanted warning to the suspect");
            Assert.That(captions.WantedWarningSeconds, Is.InRange(895f, 900f),
                "the caption must show the 15 minute wanted duration");
        });

        var firstDeadline = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            Assert.That(bounties.WantedWarningSoundCount, Is.EqualTo(1),
                "the wanted warning must be sent and played once when the warrant starts");
            firstDeadline = GetWantedDeadline(bounties, pirateMind);
            Assert.That(firstDeadline - timing.CurTime, Is.InRange(TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15)),
                "the warrant deadline must be 15 minutes away");
        });

        // Like other captions, the warning fades out by itself even while still in the gray zone.
        await WaitWantedCaption(pair, captions, false);

        // Staying in the gray zone extends the warrant timer without keeping the caption on screen.
        await server.WaitRunTicks(45);
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WantedWarningActive, Is.False,
                "staying in the gray zone must not keep the wanted caption on screen");
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(GetWantedDeadline(bounties, pirateMind), Is.GreaterThan(firstDeadline),
                "the timer must be extended while the pirate stays in the gray zone");
            Assert.That(bounties.WantedWarningSoundCount, Is.EqualTo(1),
                "staying in the gray zone must not replay the warning sound");

            // Leaving the gray zone keeps the suspect wanted without a persistent HUD timer.
            xform.SetWorldPosition(pirate, stationCenter + redOffset);
            Assert.That(zones.GetZone(pirate), Is.EqualTo(SectorZoneKind.Red));
        });
        await server.WaitRunTicks(45);
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WantedWarningActive, Is.False,
                "leaving the gray zone must not pop up the wanted caption again");
        });

        var leftDeadline = TimeSpan.Zero;
        await server.WaitAssertion(() =>
        {
            leftDeadline = GetWantedDeadline(bounties, pirateMind);
            Assert.That(bounties.GetSecurityBountyTargets().Any(t => t.MindId == pirateMind), Is.True,
                "a suspect who entered the gray zone stays wanted after leaving it");
            Assert.That(bounties.WantedWarningSoundCount, Is.EqualTo(1),
                "leaving the wanted zone must not replay the warning sound");
        });

        // Re-entering the gray zone before the timer expires extends it back to 15 minutes.
        await server.WaitPost(() => xform.SetWorldPosition(pirate, stationCenter + grayOffset));
        await server.WaitRunTicks(45);
        await pair.RunTicksSync(10);

        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WantedWarningActive, Is.False,
                "re-entering while already wanted must not show the warning caption again");
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(GetWantedDeadline(bounties, pirateMind), Is.GreaterThan(leftDeadline),
                "re-entering the gray zone must extend the timer");
            Assert.That(bounties.WantedWarningSoundCount, Is.EqualTo(1),
                "re-entering while already wanted must not replay the warning sound");

            bool Wanted(EntityUid mind) => bounties.GetSecurityBountyTargets().Any(t => t.MindId == mind);

            // The green zone inside the station shield also starts the timer.
            xform.SetWorldPosition(pirate, stationCenter + redOffset);
            xform.SetWorldPosition(typan, stationCenter);
            Assert.That(zones.GetZone(typan), Is.EqualTo(SectorZoneKind.Green));
            Assert.That(Wanted(typanMind), Is.True, "a Taipan in the station green zone must be wanted");
            xform.SetWorldPosition(typan, stationCenter - redOffset);
            Assert.That(zones.GetZone(typan), Is.EqualTo(SectorZoneKind.Red));
            Assert.That(Wanted(typanMind), Is.True, "a Taipan who left the wanted zone stays wanted for 15 minutes");

            // Once the timer runs out, red space clears the warrant.
            ExpireSecurityBountyWarrant(timing, bounties, pirateMind);
            ExpireSecurityBountyWarrant(timing, bounties, typanMind);
            Assert.That(Wanted(pirateMind), Is.False, "the pirate is off the board after the timer expires");
            Assert.That(Wanted(typanMind), Is.False, "the Taipan is off the board after the timer expires");
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            Assert.That(captions.WantedWarningActive, Is.False,
                "the wanted caption must stay hidden once it faded out");
        });

        await server.WaitAssertion(() =>
        {
            bool Wanted(EntityUid mind) => bounties.GetSecurityBountyTargets().Any(t => t.MindId == mind);

            // Re-entering after expiry starts a new warrant and warns the suspect again.
            xform.SetWorldPosition(pirate, stationCenter + grayOffset);
            xform.SetWorldPosition(typan, stationCenter - grayOffset);
            Assert.That(Wanted(pirateMind), Is.True, "re-entering the gray zone puts the pirate back on the board");
            Assert.That(Wanted(typanMind), Is.True, "re-entering the gray zone puts the Taipan back on the board");
        });
        await WaitWantedCaption(pair, captions, true);
        await server.WaitAssertion(() =>
        {
            Assert.That(bounties.WantedWarningSoundCount, Is.EqualTo(2),
                "re-entering the gray zone after the timer expires must warn the suspect again");
        });

        await pair.CleanReturnAsync();
    }

    private static async Task WaitWantedCaption(TestPair pair, LocationCaptionSystem captions, bool expected)
    {
        // Captions use wall-clock RealTime while manual ticks run faster than real time.
        for (var i = 0; i < 50 && captions.WantedWarningActive != expected; i++)
        {
            await pair.RunTicksSync(2);
            await Task.Delay(100);
        }

        Assert.That(captions.WantedWarningActive, Is.EqualTo(expected),
            "wanted caption did not reach the expected visibility state in time");
    }

    private static Dictionary<EntityUid, TimeSpan> GetWantedDeadlines(SecurityBountySystem bounties)
    {
        var field = typeof(SecurityBountySystem).GetField("_wantedUntil", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (Dictionary<EntityUid, TimeSpan>) field.GetValue(bounties)!;
    }

    private static void ExpireSecurityBountyWarrant(IGameTiming timing, SecurityBountySystem bounties, EntityUid mindId)
    {
        GetWantedDeadlines(bounties)[mindId] = timing.CurTime - TimeSpan.FromSeconds(1);
    }

    private static TimeSpan GetWantedDeadline(SecurityBountySystem bounties, EntityUid mindId)
    {
        return GetWantedDeadlines(bounties)[mindId];
    }
}
