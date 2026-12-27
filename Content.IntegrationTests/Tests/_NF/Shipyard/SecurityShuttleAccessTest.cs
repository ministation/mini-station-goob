// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Doors.Systems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Doors.Components;
using Content.Shared.Preferences;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

/// <summary>
/// Regression for security staff boarding a shuttle bought at the security shipyard console:
/// verifies the runtime SecurityOfficer ID access, shipyard console access, that the bought
/// NFSD shuttle docks to the outpost and that its airlocks are powered, unbolted and openable,
/// including after the ship is returned to the hangar and recalled from its snapshot.
/// </summary>
[TestFixture]
public sealed class SecurityShuttleAccessTest
{
    [Test]
    public async Task SecurityOfficerCanBoardPurchasedSecurityShuttle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var loader = server.System<MapLoaderSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var doors = server.System<DoorSystem>();
        var access = server.System<AccessReaderSystem>();
        var yard = server.System<ShipyardSystem>();

        EntityUid station = default;
        EntityUid outpost = default;
        EntityUid console = default;
        EntityUid officer = default;
        var credits = 1_000_000;
        var owner = Guid.NewGuid();

        void Pay(int price, Func<bool> deliver)
        {
            if (credits < price)
                return;
            credits -= price;
            if (!deliver())
                credits += price;
        }

        void Purchase(string vesselId, bool recall = false, int slot = -1)
        {
            var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            comp.NextPurchaseTime = TimeSpan.Zero;
            var msg = new ShipyardConsolePurchaseMessage(vesselId, recall, slot) { Actor = officer };
            yard.Order((console, comp), officer, owner, msg, () => true, Pay);
        }

        await server.WaitPost(() =>
        {
            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/nfsd.yml"), out var loaded), Is.True,
                "nfsd.yml must load as a grid.");
            outpost = loaded!.Value.Owner;
            stationSystem.AddGridToStation(station, outpost);

            var profile = HumanoidCharacterProfile.Random();
            officer = spawning.SpawnPlayerMob(new EntityCoordinates(outpost, new Vector2(7.5f, 4.5f)),
                "SecurityOfficer", profile, station: station);

            var consoles = entMan.EntityQueryEnumerator<ShipyardConsoleComponent, MetaDataComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var meta, out var xform))
            {
                if (xform.GridUid == outpost && meta.EntityPrototype?.ID == "ComputerShipyardSecurity")
                {
                    console = uid;
                    break;
                }
            }
        });
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            // The real spawn path must put Security, External and Brig on the officer's ID card.
            var tags = access.FindAccessTags(officer);
            Assert.That(tags, Does.Contain(new ProtoId<AccessLevelPrototype>("Security")),
                "SecurityOfficer ID must grant Security access.");
            Assert.That(tags, Does.Contain(new ProtoId<AccessLevelPrototype>("External")),
                "SecurityOfficer ID must grant External access to shuttle docking airlocks.");
            Assert.That(tags, Does.Contain(new ProtoId<AccessLevelPrototype>("Brig")),
                "SecurityOfficer ID must grant Brig access.");
            Assert.That(console, Is.Not.EqualTo(default(EntityUid)), "nfsd.yml must contain ComputerShipyardSecurity.");
            Assert.That(access.IsAllowed(officer, console), Is.True,
                "SecurityOfficer must be able to use ComputerShipyardSecurity.");
        });

        foreach (var vessel in new[] { "Paladin" })
        {
            var gridsBefore = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
            await server.WaitAssertion(() => Purchase(vessel));
            await server.WaitIdleAsync();
            await server.WaitRunTicks(20);

            EntityUid ship = default;
            await server.WaitAssertion(() =>
            {
                var spawned = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => !gridsBefore.Contains(g)).ToArray();
                Assert.That(spawned.Length, Is.EqualTo(1), $"{vessel} purchase must spawn one shuttle grid.");
                ship = spawned[0];
            });

            await PoolManager.WaitUntil(server, () =>
            {
                var query = entMan.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
                var any = false;
                while (query.MoveNext(out _, out var airlock, out var xform))
                {
                    if (xform.GridUid != ship)
                        continue;
                    any = true;
                    if (!airlock.Powered)
                        return false;
                }
                return any;
            }, maxTicks: 600);

            await server.WaitAssertion(() =>
            {
                var docking = entMan.EntityQueryEnumerator<DockingComponent, TransformComponent>();
                var docked = false;
                while (docking.MoveNext(out _, out var dock, out var xform))
                {
                    if (xform.GridUid == ship && dock.DockedWith != null)
                        docked = true;
                }
                Assert.That(docked, Is.True, $"{vessel} bought at the security outpost must be docked to it.");

                var failures = new List<string>();
                var airlocks = entMan.EntityQueryEnumerator<AirlockComponent, DoorComponent, MetaDataComponent, TransformComponent>();
                var checkedAirlocks = 0;
                while (airlocks.MoveNext(out var uid, out var airlock, out var door, out var meta, out var xform))
                {
                    if (xform.GridUid != ship)
                        continue;
                    checkedAirlocks++;
                    var proto = meta.EntityPrototype?.ID ?? "unknown";
                    if (!access.IsAllowed(officer, uid))
                        failures.Add($"{proto} denies SecurityOfficer access");
                    if (doors.IsBolted(uid))
                    {
                        if (door.State is not (DoorState.Open or DoorState.Opening))
                            failures.Add($"{proto} is bolted and closed ({door.State})");
                        continue;
                    }
                    if (!airlock.Powered)
                        failures.Add($"{proto} has no power");
                    if (!doors.TryOpen(uid, door, officer))
                        failures.Add($"{proto} did not open for SecurityOfficer ({door.State})");
                }
                Assert.That(checkedAirlocks, Is.GreaterThan(0), $"{vessel} must have airlocks.");
                Assert.That(failures, Is.Empty, $"{vessel}: " + string.Join("; ", failures));

                AssertApcsAllowed(entMan, access, officer, ship, vessel);
            });

            if (vessel == "Paladin")
            {
                // Leave the ship with its APC breaker off; recall must turn it back on.
                await server.WaitAssertion(() =>
                {
                    var apcSystem = server.System<ApcSystem>();
                    var apcs = entMan.EntityQueryEnumerator<ApcComponent, TransformComponent>();
                    while (apcs.MoveNext(out var apcUid, out var apc, out var apcXform))
                    {
                        if (apcXform.GridUid == ship && apc.MainBreakerEnabled)
                            apcSystem.ApcToggleBreaker(apcUid, apc);
                    }
                });
                await server.WaitRunTicks(2);

                // Returning to the hangar and recalling from the saved snapshot must keep doors usable.
                await server.WaitAssertion(() => Purchase(vessel, recall: true, slot: 0));
                await PoolManager.WaitUntil(server, () => !entMan.EntityExists(ship), maxTicks: 600);

                var recallBefore = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
                await server.WaitAssertion(() => Purchase(vessel, recall: true, slot: 0));
                await server.WaitIdleAsync();
                await server.WaitRunTicks(20);

                ship = default;
                await server.WaitAssertion(() =>
                {
                    var restored = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => !recallBefore.Contains(g)).ToArray();
                    Assert.That(restored.Length, Is.EqualTo(1), "Recalled Paladin must spawn one shuttle grid.");
                    ship = restored[0];
                    var query = entMan.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
                    var restoredAirlocks = 0;
                    while (query.MoveNext(out _, out _, out var xform))
                    {
                        if (xform.GridUid == ship)
                            restoredAirlocks++;
                    }
                    Assert.That(restoredAirlocks, Is.GreaterThan(0), "Recalled Paladin must keep its airlocks.");
                });

                await server.WaitRunTicks(20);

                await WaitForPowered(pair, entMan, ship);

                await server.WaitAssertion(() =>
                {
                    var failures = new List<string>();
                    var airlocks = entMan.EntityQueryEnumerator<AirlockComponent, DoorComponent, MetaDataComponent, TransformComponent>();
                    var checkedAirlocks = 0;
                    while (airlocks.MoveNext(out var uid, out var airlock, out var door, out var meta, out var xform))
                    {
                        if (xform.GridUid != ship)
                            continue;
                        checkedAirlocks++;
                        var proto = meta.EntityPrototype?.ID ?? "unknown";
                        if (!access.IsAllowed(officer, uid))
                            failures.Add($"{proto} denies SecurityOfficer access after recall");
                        if (doors.IsBolted(uid))
                        {
                            if (door.State is not (DoorState.Open or DoorState.Opening))
                                failures.Add($"{proto} is bolted and closed after recall ({door.State})");
                            continue;
                        }
                        if (!airlock.Powered)
                            failures.Add($"{proto} has no power after recall");
                        if (!doors.TryOpen(uid, door, officer))
                            failures.Add($"{proto} did not open after recall ({door.State})");
                    }
                    Assert.That(checkedAirlocks, Is.GreaterThan(0), "Recalled Paladin must have airlocks.");
                    Assert.That(failures, Is.Empty, "Paladin after recall: " + string.Join("; ", failures));

                    AssertApcsAllowed(entMan, access, officer, ship, "Recalled Paladin");
                });
            }
        }

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmpressConsoleSellsShuttleOutsideStation()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var mapSystem = server.System<SharedMapSystem>();
        var stationSystem = server.System<StationSystem>();
        var loader = server.System<MapLoaderSystem>();
        var spawning = server.System<StationSpawningSystem>();
        var docking = server.System<DockingSystem>();
        var yard = server.System<ShipyardSystem>();

        EntityUid station = default;
        EntityUid outpost = default;
        EntityUid officer = default;
        EntityUid outpostConsole = default;
        var credits = 1_000_000;

        void Pay(int price, Func<bool> deliver)
        {
            if (credits < price)
                return;
            credits -= price;
            if (!deliver())
                credits += price;
        }

        void Order(EntityUid console, Guid owner, string vesselId)
        {
            var comp = entMan.GetComponent<ShipyardConsoleComponent>(console);
            comp.NextPurchaseTime = TimeSpan.Zero;
            var msg = new ShipyardConsolePurchaseMessage(vesselId) { Actor = officer };
            yard.Order((console, comp), officer, owner, msg, () => true, Pay);
        }

        await server.WaitPost(() =>
        {
            station = entMan.SpawnEntity("StandardNanotrasenStation", MapCoordinates.Nullspace);
            Assert.That(loader.TryLoadGrid(map.MapId, new ResPath("/Maps/_NF/POI/nfsd.yml"), out var loaded), Is.True,
                "nfsd.yml must load as a grid.");
            outpost = loaded!.Value.Owner;
            stationSystem.AddGridToStation(station, outpost);

            var profile = HumanoidCharacterProfile.Random();
            officer = spawning.SpawnPlayerMob(new EntityCoordinates(outpost, new Vector2(7.5f, 4.5f)),
                "SecurityOfficer", profile, station: station);

            var consoles = entMan.EntityQueryEnumerator<ShipyardConsoleComponent, MetaDataComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var meta, out var xform))
            {
                if (xform.GridUid == outpost && meta.EntityPrototype?.ID == "ComputerShipyardSecurity")
                {
                    outpostConsole = uid;
                    break;
                }
            }
        });
        await server.WaitRunTicks(2);

        EntityUid empress = default;
        await server.WaitAssertion(() =>
        {
            Assert.That(outpostConsole, Is.Not.EqualTo(default(EntityUid)),
                "nfsd.yml must contain ComputerShipyardSecurity.");
            var before = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
            Order(outpostConsole, Guid.NewGuid(), "Empress");
            Assert.That(credits, Is.EqualTo(1_000_000 - 165_000),
                "Empress must be charged at the security console price.");
            empress = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner)
                .Single(g => !before.Contains(g));
            Assert.That(stationSystem.GetOwningStation(empress), Is.Null,
                "a security vessel bought for a player must not be added to the station.");
        });
        await server.WaitIdleAsync();
        await server.WaitRunTicks(20);

        EntityUid empressConsole = default;
        await server.WaitAssertion(() =>
        {
            var consoles = entMan.EntityQueryEnumerator<ShipyardConsoleComponent, MetaDataComponent, TransformComponent>();
            while (consoles.MoveNext(out var uid, out _, out var meta, out var xform))
            {
                if (xform.GridUid == empress && meta.EntityPrototype?.ID == "ComputerShipyardSecurity")
                {
                    empressConsole = uid;
                    break;
                }
            }
            Assert.That(empressConsole, Is.Not.EqualTo(default(EntityUid)),
                "Empress must contain ComputerShipyardSecurity.");
        });

        async Task BuyFromEmpress(string vesselId, int price)
        {
            await server.WaitAssertion(() =>
            {
                var before = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
                var balanceBefore = credits;
                Order(empressConsole, Guid.NewGuid(), vesselId);
                Assert.That(credits, Is.EqualTo(balanceBefore - price),
                    $"the Empress shipyard console must charge {price} for {vesselId}.");
                var spawned = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner)
                    .Where(g => !before.Contains(g)).ToArray();
                Assert.That(spawned.Length, Is.EqualTo(1),
                    $"the Empress shipyard console must launch one {vesselId}.");
                var ship = spawned[0];
                Assert.That(entMan.GetComponent<TransformComponent>(ship).MapID, Is.EqualTo(map.MapId),
                    $"a {vesselId} bought from the Empress console must arrive on the ship's map.");
                Assert.That(stationSystem.GetOwningStation(ship), Is.Null,
                    $"the launched {vesselId} must not be added to the station.");
            });
        }

        // Real reported path: the Empress arrives at the outpost and its own console sells another vessel.
        await BuyFromEmpress("Paladin", 34_220);

        // A console on a ship that is not docked must still let the ship sell vessels nearby.
        await server.WaitAssertion(() => docking.UndockDocks(empress));
        await BuyFromEmpress("Fighter", 9_000);

        // Expedition vessels still require a station-backed console.
        await server.WaitAssertion(() =>
        {
            var expeditionConsole = entMan.SpawnEntity("ComputerTabletopShipyardExpedition",
                new EntityCoordinates(empress, 0.5f, 0.5f));
            var before = mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).ToHashSet();
            var balanceBefore = credits;
            Order(expeditionConsole, Guid.NewGuid(), "Charon");
            Assert.Multiple(() =>
            {
                Assert.That(credits, Is.EqualTo(balanceBefore),
                    "an expedition vessel must not be charged when the console is outside a station.");
                Assert.That(mapSystem.GetAllGrids(map.MapId).Select(g => g.Owner).Where(g => !before.Contains(g)),
                    Is.Empty, "an expedition vessel must not launch without a station.");
            });
        });

        await server.WaitPost(() => entMan.DeleteEntity(station));
        await pair.CleanReturnAsync();
    }

    private static async Task WaitForPowered(TestPair pair, IEntityManager entMan, EntityUid ship)
    {
        await PoolManager.WaitUntil(pair.Server, () =>
        {
            var query = entMan.EntityQueryEnumerator<AirlockComponent, TransformComponent>();
            var any = false;
            while (query.MoveNext(out _, out var airlock, out var xform))
            {
                if (xform.GridUid != ship)
                    continue;
                any = true;
                if (!airlock.Powered)
                    return false;
            }
            return any;
        }, maxTicks: 600);
    }

    private static void AssertApcsAllowed(IEntityManager entMan, AccessReaderSystem access, EntityUid officer, EntityUid ship, string label)
    {
        var checkedApcs = 0;
        var apcs = entMan.EntityQueryEnumerator<ApcComponent, MetaDataComponent, TransformComponent>();
        while (apcs.MoveNext(out var uid, out _, out var meta, out var xform))
        {
            if (xform.GridUid != ship)
                continue;
            checkedApcs++;
            var apcComp = entMan.GetComponent<ApcComponent>(uid);
            Assert.That(apcComp.MainBreakerEnabled, Is.True,
                $"{label}: {meta.EntityPrototype?.ID ?? "APC"} must be enabled on launch.");
            Assert.That(access.IsAllowed(officer, uid), Is.True,
                $"{label}: {meta.EntityPrototype?.ID ?? "APC"} must allow SecurityOfficer access.");
        }
        Assert.That(checkedApcs, Is.GreaterThan(0), $"{label} must have an APC.");
    }
}
