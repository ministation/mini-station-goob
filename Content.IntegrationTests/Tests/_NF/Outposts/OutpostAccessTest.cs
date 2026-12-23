// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Roles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Outposts;

[TestFixture]
public sealed class OutpostAccessTest
{
    private static readonly ProtoId<JobPrototype> WardenHelper = "WardenHelper";
    private static readonly ProtoId<JobPrototype> SecurityOfficer = "SecurityOfficer";
    private static readonly ProtoId<JobPrototype> SecurityCadet = "SecurityCadet";
    private static readonly ProtoId<JobPrototype> Pilot = "Pilot";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> GuildMaster = "AdventurerGuildMaster";
    private static readonly ProtoId<JobPrototype> CargoTechnician = "CargoTechnician";
    private static readonly ProtoId<JobPrototype> SalvageSpecialist = "SalvageSpecialist";
    private static readonly ProtoId<JobPrototype> TypanCargotech = "TypanCargotech";
    private static readonly ProtoId<JobPrototype> TypanCommander = "TypanCommander";

    [Test]
    public async Task NfsdOutpostSecurityStaffCanUseTheirAreas()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var access = server.System<AccessReaderSystem>();

        await server.WaitAssertion(() =>
        {
            mapSystem.CreateMap(out var mapId);
            Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath("/Maps/_NF/POI/nfsd.yml"), out var loaded), Is.True,
                "nfsd.yml must load as a grid.");
            var grid = loaded!.Value.Owner;

            var mobs = new Dictionary<string, EntityUid>
            {
                ["WardenHelper"] = SpawnRoleMob(entMan, grid, server.ProtoMan, WardenHelper),
                ["SecurityOfficer"] = SpawnRoleMob(entMan, grid, server.ProtoMan, SecurityOfficer),
                ["SecurityCadet"] = SpawnRoleMob(entMan, grid, server.ProtoMan, SecurityCadet),
                ["Pilot"] = SpawnRoleMob(entMan, grid, server.ProtoMan, Pilot),
                ["Passenger"] = SpawnRoleMob(entMan, grid, server.ProtoMan, Passenger),
            };
            var entities = CollectByPrototype(entMan, grid);

            // The warden helper leads the outpost, so they must reach the head of security office,
            // communications console, wardens locker and armory.
            foreach (var proto in new[]
            {
                "AirlockHeadOfSecurityLocked",
                "AirlockArmoryGlassLocked",
                "AirlockDetectiveLocked",
                "AirlockSecurityLocked",
                "AirlockSecurityGlassLocked",
                "AirlockBrigGlassLocked",
                "HighSecArmoryLocked",
                "LockerHeadOfSecurityFilled",
                "LockerWardenFilled",
                "LockerSecurityFilled",
                "LockerDetectiveFilled",
                "LockerEvidence",
                "GunSafeBaseSecure",
                "ComputerTabletopComms",
                "ComputerTabletopCriminalRecords",
                "ComputerShipyardSecurity",
                "ComputerTabletopShipyardSecurity",
            })
            {
                AssertAccess(access, entities, proto, mobs["WardenHelper"], true, "Warden helper must have access to");
            }

            foreach (var role in new[] { "SecurityOfficer", "SecurityCadet", "Pilot" })
            {
                foreach (var proto in new[]
                {
                    "AirlockSecurityLocked",
                    "AirlockSecurityGlassLocked",
                    "AirlockBrigGlassLocked",
                    "LockerSecurityFilled",
                    "LockerEvidence",
                    "ComputerTabletopCriminalRecords",
                    "ComputerShipyardSecurity",
                    "ComputerTabletopShipyardSecurity",
                })
                {
                    AssertAccess(access, entities, proto, mobs[role], true, $"{role} must have access to");
                }

                foreach (var proto in new[]
                {
                    "AirlockHeadOfSecurityLocked",
                    "AirlockArmoryGlassLocked",
                    "AirlockDetectiveLocked",
                    "HighSecArmoryLocked",
                    "LockerHeadOfSecurityFilled",
                    "LockerWardenFilled",
                    "LockerDetectiveFilled",
                    "GunSafeBaseSecure",
                    "ComputerTabletopComms",
                })
                {
                    AssertAccess(access, entities, proto, mobs[role], false, $"{role} must not have access to");
                }
            }

            foreach (var proto in new[]
            {
                "AirlockHeadOfSecurityLocked",
                "AirlockArmoryGlassLocked",
                "AirlockDetectiveLocked",
                "AirlockSecurityLocked",
                "AirlockBrigGlassLocked",
                "HighSecArmoryLocked",
                "LockerHeadOfSecurityFilled",
                "LockerWardenFilled",
                "LockerSecurityFilled",
                "GunSafeBaseSecure",
                "ComputerTabletopComms",
                "ComputerShipyardSecurity",
            })
            {
                AssertAccess(access, entities, proto, mobs["Passenger"], false, "Passenger must not have access to");
            }

            // Public services on the outpost must stay available to ordinary arrivals.
            foreach (var proto in new[]
            {
                "AirlockGlass",
                "AirlockExternalGlass",
                "AirlockExternalShuttleLocked",
                "ComputerTabletopBankATM",
                "ComputerBankATM",
                "ComputerWallmountBankATM",
                "ComputerTabletopStationRecords",
                "ComputerTabletopRadar",
                "ComputerPalletConsole",
            })
            {
                AssertAccess(access, entities, proto, mobs["Passenger"], true, "Passenger must have access to");
            }

            // A pilot must never spawn inside the head of security office, because pilots cannot open its doors.
            Assert.That(entities.TryGetValue("SpawnPointPilot", out var pilotSpawns) && pilotSpawns.Count == 5, Is.True,
                "nfsd.yml must keep all five pilot spawn points.");
            foreach (var spawn in pilotSpawns!)
            {
                var pos = entMan.GetComponent<TransformComponent>(spawn).LocalPosition;
                var inHosOffice = pos.X > 0f && pos.X < 5f && pos.Y > 19f && pos.Y < 23f;
                Assert.That(inHosOffice, Is.False, $"Pilot spawn at {pos} must be outside the head of security office.");
            }

            AssertSpawnsReachable(entMan, server.ProtoMan, access, grid, entities,
                new Dictionary<string, ProtoId<JobPrototype>>
                {
                    ["SpawnPointWardenHelper"] = WardenHelper,
                    ["SpawnPointSecurityOfficer"] = SecurityOfficer,
                    ["SpawnPointSecurityCadet"] = SecurityCadet,
                    ["SpawnPointPilot"] = Pilot,
                });

            mapSystem.DeleteMap(mapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TrademallAndLodgeRolesCanUsePublicServicesAndAreNotTrapped()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var access = server.System<AccessReaderSystem>();

        await server.WaitAssertion(() =>
        {
            // Trade mall: the guild master and passengers must be able to use the public consoles and docks.
            mapSystem.CreateMap(out var tradeMapId);
            Assert.That(mapLoader.TryLoadGrid(tradeMapId, new ResPath("/Maps/_NF/POI/trademall.yml"), out var tradeLoaded), Is.True);
            var tradeGrid = tradeLoaded!.Value.Owner;
            var tradeEntities = CollectByPrototype(entMan, tradeGrid);
            var guildMasterMob = SpawnRoleMob(entMan, tradeGrid, server.ProtoMan, GuildMaster);
            var tradePassengerMob = SpawnRoleMob(entMan, tradeGrid, server.ProtoMan, Passenger);

            foreach (var mob in new[] { guildMasterMob, tradePassengerMob })
            {
                foreach (var proto in new[]
                {
                    "AirlockGlass",
                    "AirlockExternalGlass",
                    "AirlockExternalGlassLocked",
                    "AirlockExternalGlassShuttleLocked",
                    "AirlockHatchMaintenance",
                    "ComputerShipyardPublic",
                    "ComputerShipyardScrap",
                    "ComputerShipyardSr",
                    "ComputerPalletConsole",
                    "ComputerWallmountBankATM",
                    "ComputerBankATM",
                })
                {
                    AssertAccess(access, tradeEntities, proto, mob, true, "Public trademall services must allow");
                }

                foreach (var proto in new[]
                {
                    "AirlockCommandGlassLocked",
                    "AirlockSecurityLocked",
                    "AirlockSecurityGlassLocked",
                    "AirlockBrigGlassLocked",
                    "AirlockServiceLocked",
                    "HighSecCommandLocked",
                    "ComputerCargoOrders",
                    "ComputerComms",
                })
                {
                    AssertAccess(access, tradeEntities, proto, mob, false, "Protected trademall areas must deny");
                }
            }

            AssertSpawnsReachable(entMan, server.ProtoMan, access, tradeGrid, tradeEntities,
                new Dictionary<string, ProtoId<JobPrototype>>
                {
                    ["SpawnPointAdventurerGuildMaster"] = GuildMaster,
                    ["SpawnPointPassenger"] = Passenger,
                });
            mapSystem.DeleteMap(tradeMapId);

            // Expedition lodge: both pilots and passengers rely on public doors, consoles and ATMs.
            mapSystem.CreateMap(out var lodgeMapId);
            Assert.That(mapLoader.TryLoadGrid(lodgeMapId, new ResPath("/Maps/_NF/POI/lodge.yml"), out var lodgeLoaded), Is.True);
            var lodgeGrid = lodgeLoaded!.Value.Owner;
            var lodgeEntities = CollectByPrototype(entMan, lodgeGrid);
            var lodgePilotMob = SpawnRoleMob(entMan, lodgeGrid, server.ProtoMan, Pilot);
            var lodgePassengerMob = SpawnRoleMob(entMan, lodgeGrid, server.ProtoMan, Passenger);

            foreach (var mob in new[] { lodgePilotMob, lodgePassengerMob })
            {
                foreach (var proto in new[]
                {
                    "AirlockSecurity",
                    "AirlockSecurityGlass",
                    "AirlockExternalGlass",
                    "AirlockMaint",
                    "ComputerShuttleMiningLavaland",
                    "ComputerTabletopShipyardExpedition",
                    "ComputerWallmountBankATM",
                    "ComputerTabletopRadar",
                    "ComputerTabletopStationRecords",
                })
                {
                    AssertAccess(access, lodgeEntities, proto, mob, true, "Lodge public services must allow");
                }
            }

            AssertAccess(access, lodgeEntities, "AirlockEngineeringLocked", lodgePilotMob, false,
                "Pilot must not open the lodge engineering room.");
            AssertAccess(access, lodgeEntities, "AirlockEngineeringLocked", lodgePassengerMob, false,
                "Passenger must not open the lodge engineering room.");

            AssertSpawnsReachable(entMan, server.ProtoMan, access, lodgeGrid, lodgeEntities,
                new Dictionary<string, ProtoId<JobPrototype>>
                {
                    ["SpawnPointPilot"] = Pilot,
                    ["SpawnPointLatejoin"] = Passenger,
                });
            mapSystem.DeleteMap(lodgeMapId);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TradingOutpostsAllowExpectedCargoCrews()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var access = server.System<AccessReaderSystem>();

        await server.WaitAssertion(() =>
        {
            mapSystem.CreateMap(out var oldTradeMapId);
            Assert.That(mapLoader.TryLoadGrid(oldTradeMapId, new ResPath("/Maps/_Goobstation/Shuttles/trading_outpost.yml"), out var oldLoaded), Is.True);
            var oldGrid = oldLoaded!.Value.Owner;
            var oldEntities = CollectByPrototype(entMan, oldGrid);
            var cargoMob = SpawnRoleMob(entMan, oldGrid, server.ProtoMan, CargoTechnician);
            var salvageMob = SpawnRoleMob(entMan, oldGrid, server.ProtoMan, SalvageSpecialist);

            foreach (var proto in new[]
            {
                "AirlockCargoLocked",
                "AirlockExternalGlassCargoLocked",
                "AirlockExternalGlassShuttleLocked",
                "AirlockMaintLocked",
                "ComputerShipyardPublic",
                "ComputerPalletConsole",
                "ComputerBankATM",
            })
            {
                AssertAccess(access, oldEntities, proto, cargoMob, true, "Cargo technicians must have access to");
            }

            // Salvage specialists arrive with external access, so they can also open the docking airlocks.
            foreach (var proto in new[]
            {
                "AirlockCargoLocked",
                "AirlockExternalGlassCargoLocked",
                "AirlockExternalGlassShuttleLocked",
                "AirlockMaintLocked",
                "ComputerShipyardPublic",
                "ComputerPalletConsole",
                "ComputerBankATM",
            })
            {
                AssertAccess(access, oldEntities, proto, salvageMob, true, "Salvage specialists must have access to");
            }

            AssertAccess(access, oldEntities, "AirlockCentralCommandLocked", cargoMob, false,
                "Cargo technicians must not open the central command room of the old trade outpost.");
            AssertAccess(access, oldEntities, "AirlockCentralCommandLocked", salvageMob, false,
                "Salvage specialists must not open the central command room of the old trade outpost.");
            mapSystem.DeleteMap(oldTradeMapId);

            mapSystem.CreateMap(out var typanMapId);
            Assert.That(mapLoader.TryLoadGrid(typanMapId, new ResPath("/Maps/Shuttles/typan_trade_station.yml"), out var typanLoaded), Is.True);
            var typanGrid = typanLoaded!.Value.Owner;
            var typanEntities = CollectByPrototype(entMan, typanGrid);
            var typanCargoMob = SpawnRoleMob(entMan, typanGrid, server.ProtoMan, TypanCargotech);
            var typanCommanderMob = SpawnRoleMob(entMan, typanGrid, server.ProtoMan, TypanCommander);

            foreach (var proto in new[]
            {
                "AirlockTypanCargoLocked",
                "AirlockTypanGlassCargoLocked",
                "ComputerPalletConsole",
            })
            {
                AssertAccess(access, typanEntities, proto, typanCargoMob, true, "Typan cargo technicians must have access to");
                AssertAccess(access, typanEntities, proto, typanCommanderMob, true, "Typan command must have access to");
            }
            AssertAccess(access, typanEntities, "HighSecDoorTypanLocked", typanCargoMob, false,
                "Typan cargo technicians must not open the vault.");
            AssertAccess(access, typanEntities, "HighSecDoorTypanLocked", typanCommanderMob, true,
                "Typan command must be able to open the vault.");
            mapSystem.DeleteMap(typanMapId);
        });

        await pair.CleanReturnAsync();
    }

    private static EntityUid SpawnRoleMob(IEntityManager entMan, EntityUid grid, IPrototypeManager protoMan, ProtoId<JobPrototype> jobId)
    {
        var mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(grid, new System.Numerics.Vector2(0.5f, 0.5f)));
        entMan.EnsureComponent<AccessComponent>(mob);
        entMan.System<SharedAccessSystem>().SetAccessToJob(mob, protoMan.Index(jobId), extended: false);
        return mob;
    }

    private static Dictionary<string, List<EntityUid>> CollectByPrototype(IEntityManager entMan, EntityUid grid)
    {
        var result = new Dictionary<string, List<EntityUid>>();
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.GridUid != grid || meta.EntityPrototype is not { } proto)
                continue;
            if (!result.TryGetValue(proto.ID, out var list))
                result[proto.ID] = list = new List<EntityUid>();
            list.Add(uid);
        }
        return result;
    }

    private static void AssertAccess(
        AccessReaderSystem access,
        IReadOnlyDictionary<string, List<EntityUid>> entities,
        string protoId,
        EntityUid roleMob,
        bool expected,
        string message)
    {
        Assert.That(entities.TryGetValue(protoId, out var list) && list.Count > 0, Is.True,
            $"{protoId} must be present on the map.");
        foreach (var entity in list!)
        {
            Assert.That(access.IsAllowed(roleMob, entity), Is.EqualTo(expected),
                $"{message} {protoId} (entity {entity}).");
        }
    }

    private static void AssertSpawnsReachable(
        IEntityManager entMan,
        IPrototypeManager protoMan,
        AccessReaderSystem access,
        EntityUid grid,
        IReadOnlyDictionary<string, List<EntityUid>> entities,
        IReadOnlyDictionary<string, ProtoId<JobPrototype>> spawnRoles)
    {
        var mapSystem = entMan.System<SharedMapSystem>();
        var gridComp = entMan.GetComponent<MapGridComponent>(grid);
        var blockers = new Dictionary<ProtoId<JobPrototype>, HashSet<Vector2i>>();
        foreach (var jobId in spawnRoles.Values.Distinct())
        {
            var mob = SpawnRoleMob(entMan, grid, protoMan, jobId);
            blockers[jobId] = BuildBlockedTiles(entMan, access, grid, mob);
        }

        foreach (var (spawnProto, jobId) in spawnRoles)
        {
            Assert.That(entities.TryGetValue(spawnProto, out var spawns) && spawns.Count > 0, Is.True,
                $"{spawnProto} must be present on the map.");
            foreach (var spawn in spawns!)
            {
                var pos = entMan.GetComponent<TransformComponent>(spawn).LocalPosition;
                var start = ToTile(pos);
                var reachable = CountReachable(mapSystem, grid, gridComp, start, blockers[jobId]);
                Assert.That(reachable, Is.GreaterThan(64),
                    $"{jobId} spawn {spawnProto} at {pos} appears to be locked in a small room ({reachable} reachable tiles).");
            }
        }
    }

    private static HashSet<Vector2i> BuildBlockedTiles(
        IEntityManager entMan,
        AccessReaderSystem access,
        EntityUid grid,
        EntityUid roleMob)
    {
        var blocked = new HashSet<Vector2i>();
        var query = entMan.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var meta, out var xform))
        {
            if (xform.GridUid != grid || meta.EntityPrototype is not { } proto)
                continue;
            var id = proto.ID;
            var tile = ToTile(xform.LocalPosition);

            if (IsWallOrWindow(id))
            {
                blocked.Add(tile);
                continue;
            }

            if (IsDoor(id) && !id.EndsWith("Open"))
            {
                if (!access.IsAllowed(roleMob, uid))
                    blocked.Add(tile);
                continue;
            }

            if (id.StartsWith("Railing") || id.StartsWith("Barricade"))
                blocked.Add(tile);
        }

        return blocked;
    }

    private static bool IsWallOrWindow(string protoId)
    {
        if (protoId.StartsWith("Wall") && !protoId.StartsWith("Wallmount"))
            return true;
        if (protoId.Contains("Window"))
            return true;
        if (protoId.StartsWith("Grille"))
            return true;
        return false;
    }

    private static bool IsDoor(string protoId)
    {
        return protoId.Contains("Airlock")
            || protoId.StartsWith("Windoor")
            || protoId.StartsWith("HighSecDoor")
            || protoId.StartsWith("BlastDoor")
            || protoId == "SolidSecretDoor";
    }

    private static int CountReachable(
        SharedMapSystem mapSystem,
        EntityUid grid,
        MapGridComponent gridComp,
        Vector2i start,
        HashSet<Vector2i> blocked)
    {
        if (blocked.Contains(start) || mapSystem.GetTileRef(grid, gridComp, start).Tile.IsEmpty)
            return 0;

        var visited = new HashSet<Vector2i> { start };
        var queue = new Queue<Vector2i>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var offset in NewOffset)
            {
                var next = current + offset;
                if (visited.Contains(next) || blocked.Contains(next))
                    continue;
                if (mapSystem.GetTileRef(grid, gridComp, next).Tile.IsEmpty)
                    continue;
                visited.Add(next);
                queue.Enqueue(next);
            }
        }

        return visited.Count;
    }

    private static readonly Vector2i[] NewOffset =
    {
        new(1, 0),
        new(-1, 0),
        new(0, 1),
        new(0, -1),
    };

    private static Vector2i ToTile(System.Numerics.Vector2 position)
    {
        return new Vector2i((int) MathF.Floor(position.X), (int) MathF.Floor(position.Y));
    }
}
