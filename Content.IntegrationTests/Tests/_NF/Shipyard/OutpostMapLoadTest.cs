// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Spawners.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

[TestFixture]
public sealed class OutpostMapLoadTest
{
    private static readonly string[] Maps =
    [
        "/Maps/_Goobstation/Shuttles/trading_outpost.yml",
        "/Maps/_NF/POI/trademall.yml",
        "/Maps/_NF/POI/nfsd.yml",
        "/Maps/_NF/POI/lodge.yml",
        "/Maps/Shuttles/typan_trade_station.yml",
        "/Maps/Shuttles/infiltrator.yml",
        "/Maps/_NF/Shuttles/Syndicate/hunter.yml",
        "/Maps/_NF/Shuttles/Syndicate/swordfish.yml",
        "/Maps/_NF/Shuttles/Syndicate/voltage.yml",
    ];

    [Test]
    public async Task OutpostsAndSyndicateShipsLoad()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();

        await server.WaitAssertion(() =>
        {
            foreach (var path in Maps)
            {
                mapSystem.CreateMap(out var mapId);
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out _), Is.True, $"Failed to load {path}");
                mapSystem.DeleteMap(mapId);
            }

            // Both trade outposts must offer the small-vessel shipyard group.
            foreach (var path in new[] { "/Maps/_Goobstation/Shuttles/trading_outpost.yml", "/Maps/_NF/POI/trademall.yml" })
            {
                mapSystem.CreateMap(out var mapId);
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(path), out var grid), Is.True, $"Failed to load {path}");
                var hasSmallShipyard = false;
                var consoles = entMan.EntityQueryEnumerator<ShipyardConsoleComponent, TransformComponent>();
                while (consoles.MoveNext(out _, out var console, out var xform))
                {
                    if (xform.GridUid == grid!.Value.Owner && !console.Telecrystals &&
                        console.Groups.Contains(VesselGroup.Shipyard))
                    {
                        hasSmallShipyard = true;
                        break;
                    }
                }
                Assert.That(hasSmallShipyard, Is.True, $"{path} must sell small vessels for credits");

                if (path == "/Maps/_NF/POI/trademall.yml")
                {
                    var hasGuildMasterSpawn = false;
                    var spawnPoints = entMan.EntityQueryEnumerator<SpawnPointComponent, TransformComponent>();
                    while (spawnPoints.MoveNext(out _, out var spawnPoint, out var xform))
                    {
                        if (xform.GridUid == grid!.Value.Owner && spawnPoint.Job == "AdventurerGuildMaster")
                        {
                            hasGuildMasterSpawn = true;
                            break;
                        }
                    }

                    Assert.That(hasGuildMasterSpawn, Is.True,
                        $"{path} must have an Adventurers' Guild Master spawn point");
                }

                mapSystem.DeleteMap(mapId);
            }
        });

        await pair.CleanReturnAsync();
    }
}
