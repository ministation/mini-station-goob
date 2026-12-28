// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Mini.Station;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class NtRescueTest
{
    [Test]
    public async Task OnlyTreatedPatientsDeliveredToStationPayOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var em = server.EntMan;

        await server.WaitAssertion(() =>
        {
            var maps = server.System<SharedMapSystem>();
            maps.CreateMap(out var siteMap);
            try
            {
                var path = new ResPath("/Maps/_NF/Bluespace/poleseven.yml");
                Assert.That(server.System<MapLoaderSystem>().TryLoadGrid(siteMap, path, out var grid), Is.True);
                var patients = em.GetComponent<NtRescueComponent>(grid!.Value.Owner).Patients;
                Assert.That(patients, Has.Count.EqualTo(2));
                var patient = patients[0];
                var station = em.Spawn(null, new MapCoordinates(Vector2.Zero, map.MapId));
                em.EnsureComponent<StationDataComponent>(station);
                var bank = em.EnsureComponent<StationBankAccountComponent>(station);
                server.System<StationSystem>().AddGridToStation(station, map.Grid.Owner);
                var cargo = server.System<CargoSystem>();
                var accounts = cargo.GetAccounts((station, bank));
                var medical = accounts["Medical"];
                var supply = accounts["Cargo"];
                var rescue = server.System<NtRescueSystem>();
                var transform = server.System<SharedTransformSystem>();
                var arrival = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
                transform.SetCoordinates(patient, arrival);
                rescue.Update(1f);
                Assert.That(accounts["Medical"], Is.EqualTo(medical), "The patient still needs treatment");
                var damage = server.System<DamageableSystem>();
                damage.SetAllDamage(patient, 0);
                damage.SetAllDamage(patients[1], 0);
                rescue.Update(1f);
                rescue.Update(1f);
                Assert.That(patients, Has.Count.EqualTo(1), "The other patient is still aboard the wreck");
                Assert.That(accounts["Medical"], Is.EqualTo(medical + 1500));
                Assert.That(accounts["Cargo"], Is.EqualTo(supply + 1500));

                transform.SetCoordinates(patients[0], arrival);
                rescue.Update(1f);
                Assert.That(patients, Is.Empty);
                Assert.That(accounts["Medical"], Is.EqualTo(medical + 3000));
                Assert.That(accounts["Cargo"], Is.EqualTo(supply + 3000));
            }
            finally
            {
                maps.DeleteMap(siteMap);
            }
        });
        await pair.CleanReturnAsync();
    }
}
