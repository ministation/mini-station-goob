// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Server.Power.Components;
using Content.Server._Mini.TypanWar;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._NF.Outposts;

[TestFixture]
public sealed class OutpostPowerTest
{
    private static readonly string[] OutpostMaps =
    [
        "/Maps/_NF/POI/nfsd.yml",
        "/Maps/_NF/POI/trademall.yml",
        "/Maps/_NF/POI/lodge.yml",
        "/Maps/_Goobstation/Shuttles/trading_outpost.yml",
        "/Maps/Shuttles/typan_trade_station.yml",
    ];

    [Test]
    public async Task OutpostShieldStaysPoweredWithoutSmes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var power = server.System<SectorDeflectorPowerSystem>();
        var deflector = server.System<SectorDeflectorSystem>();

        await server.WaitAssertion(() =>
        {
            var shield = entMan.AddComponent<SectorDeflectorComponent>(map.Grid);
            shield.Outpost = true;
            deflector.RefreshBounds(map.Grid, shield);
            Assert.That(power.TryPower(map.Grid, shield), Is.True,
                "An outpost shield must be powered without any SMES.");
        });

        await server.WaitRunTicks(90);

        await server.WaitAssertion(() =>
        {
            var shield = entMan.GetComponent<SectorDeflectorComponent>(map.Grid);
            Assert.Multiple(() =>
            {
                Assert.That(shield.Powered, Is.True, "An outpost shield must stay powered.");
                Assert.That(shield.SmesCount, Is.EqualTo(0), "The test map has no SMES.");
                Assert.That(power.TryPower(map.Grid, shield), Is.True);
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task OutpostPowerStaysStableWithoutSunOrFuel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var mapLoader = server.System<MapLoaderSystem>();
        var mapSystem = server.System<SharedMapSystem>();
        var batterySys = server.System<SharedBatterySystem>();
        var deflector = server.System<SectorDeflectorSystem>();

        foreach (var mapPath in OutpostMaps)
        {
            MapId mapId = default;
            EntityUid grid = default;

            await server.WaitAssertion(() =>
            {
                mapSystem.CreateMap(out mapId);
                Assert.That(mapLoader.TryLoadGrid(mapId, new ResPath(mapPath), out var loaded), Is.True,
                    $"Failed to load {mapPath}.");
                grid = loaded!.Value.Owner;

                var shield = entMan.AddComponent<SectorDeflectorComponent>(grid);
                shield.Outpost = true;
                deflector.RefreshBounds(grid, shield);

                // Put storage at full charge and run generators at their nominal output so the check
                // measures permanent power balance instead of the initial ramp-up or sunlight.
                var staticSupply = 0f;
                var totalLoad = 0f;

                var batteries = entMan.EntityQueryEnumerator<BatteryComponent, TransformComponent>();
                while (batteries.MoveNext(out var uid, out var battery, out var xform))
                {
                    if (xform.GridUid == grid)
                        batterySys.SetCharge((uid, battery), battery.MaxCharge);
                }

                var suppliers = entMan.EntityQueryEnumerator<PowerSupplierComponent, TransformComponent, MetaDataComponent>();
                while (suppliers.MoveNext(out _, out var supplier, out var xform, out var meta))
                {
                    if (xform.GridUid != grid)
                        continue;

                    var protoId = meta.EntityPrototype?.ID ?? string.Empty;
                    if (protoId.StartsWith("Solar") || protoId.StartsWith("PortableGenerator"))
                    {
                        supplier.Enabled = false;
                        supplier.SupplyRampPosition = 0f;
                        continue;
                    }

                    staticSupply += supplier.MaxSupply;
                    supplier.SupplyRampRate = 1_000_000f;
                    supplier.SupplyRampPosition = supplier.MaxSupply;
                }

                var receivers = entMan.EntityQueryEnumerator<ApcPowerReceiverComponent, TransformComponent>();
                while (receivers.MoveNext(out _, out var receiver, out var xform))
                {
                    if (xform.GridUid == grid && receiver.NeedsPower && !receiver.PowerDisabled)
                        totalLoad += receiver.Load;
                }

                var consumers = entMan.EntityQueryEnumerator<PowerConsumerComponent, TransformComponent>();
                while (consumers.MoveNext(out _, out var consumer, out var xform))
                {
                    if (xform.GridUid == grid && consumer.NetworkLoad.Enabled)
                        totalLoad += consumer.DrawRate;
                }

                Assert.That(staticSupply, Is.GreaterThan(0f), $"{mapPath} must have permanent static generators.");
                Assert.That(staticSupply, Is.GreaterThanOrEqualTo(totalLoad),
                    $"{mapPath} permanent static supply ({staticSupply:0} W) must cover the base load ({totalLoad:0} W).");
            });

            await server.WaitRunTicks(90);

            var storageBefore = 0f;
            var unpoweredBefore = 0;
            await server.WaitAssertion(() =>
            {
                storageBefore = SumGridStorage(entMan, batterySys, grid);
                unpoweredBefore = CountUnpowered(entMan, grid);
                Assert.That(entMan.GetComponent<SectorDeflectorComponent>(grid).Powered, Is.True,
                    $"{mapPath} outpost shield must be powered.");
            });

            await server.WaitRunTicks(120);

            await server.WaitAssertion(() =>
            {
                var shield = entMan.GetComponent<SectorDeflectorComponent>(grid);
                var storageAfter = SumGridStorage(entMan, batterySys, grid);
                var unpoweredAfter = CountUnpowered(entMan, grid);

                Assert.That(shield.Powered, Is.True, $"{mapPath} outpost shield must stay powered.");
                Assert.That(storageAfter, Is.GreaterThanOrEqualTo(storageBefore - 5000f),
                    $"{mapPath} grid storage must not discharge without sun or fuel (before {storageBefore:0} J, after {storageAfter:0} J).");
                Assert.That(unpoweredAfter, Is.LessThanOrEqualTo(unpoweredBefore),
                    $"{mapPath} must not gain unpowered receivers (before {unpoweredBefore}, after {unpoweredAfter}).");
            });

            await server.WaitPost(() => mapSystem.DeleteMap(mapId));
        }

        await pair.CleanReturnAsync();
    }

    private static float SumGridStorage(IEntityManager entMan, SharedBatterySystem batterySys, EntityUid grid)
    {
        var total = 0f;
        var query = entMan.EntityQueryEnumerator<BatteryComponent, PowerNetworkBatteryComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var battery, out _, out var xform))
        {
            if (xform.GridUid == grid && !entMan.HasComponent<ApcComponent>(uid))
                total += batterySys.GetCharge((uid, battery));
        }
        return total;
    }

    private static int CountUnpowered(IEntityManager entMan, EntityUid grid)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<ApcPowerReceiverComponent, TransformComponent>();
        while (query.MoveNext(out _, out var receiver, out var xform))
        {
            if (xform.GridUid == grid && receiver.NeedsPower && !receiver.PowerDisabled && !receiver.Powered)
                count++;
        }
        return count;
    }
}
