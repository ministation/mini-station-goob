// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Guardian;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Shared._Goobstation.Wizard.Guardian;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Guardian;

/// <summary>
/// A polymorph replaces the host entity, and the guardian has to move to the new host and back.
/// The test checks that reverting a blood crawl jaunt does not delete the guardian or break its link to the host.
/// </summary>
[TestFixture]
[TestOf(typeof(GuardianSystem))]
public sealed class HoloparasitePolymorphTest
{
    [Test]
    public async Task HoloparasiteSurvivesHostBloodCrawlJaunt()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();

        EntityUid host = default;
        EntityUid guardian = default;
        EntityUid jaunt = default;

        await server.WaitPost(() =>
        {
            var containers = server.System<SharedContainerSystem>();
            host = entMan.SpawnEntity("MobReptilian", map.GridCoords);
            guardian = entMan.SpawnEntity("MobHoloparasiteGuardian", map.GridCoords);

            var hostComponent = entMan.EnsureComponent<GuardianHostComponent>(host);
            var guardianComponent = entMan.GetComponent<GuardianComponent>(guardian);
            guardianComponent.Host = host;

            var shared = entMan.EnsureComponent<GuardianSharedComponent>(guardian);
            shared.Host = host;

            Assert.That(containers.Insert(guardian, hostComponent.GuardianContainer), Is.True);
            hostComponent.HostedGuardian = guardian;

            jaunt = server.System<PolymorphSystem>().PolymorphEntity(host, "BloodCrawlJaunt")!.Value;
            Assert.That(entMan.Deleted(jaunt), Is.False);
        });

        await server.WaitRunTicks(2);

        await server.WaitPost(() =>
        {
            var polymorphed = entMan.GetComponent<PolymorphedEntityComponent>(jaunt);
            server.System<PolymorphSystem>().Revert((jaunt, polymorphed));
        });

        // Revert queues the polymorph entity for deletion; the host should keep its guardian.
        await server.WaitRunTicks(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(guardian), Is.False, "guardian was deleted with the polymorph entity");
            var hostComponent = entMan.GetComponent<GuardianHostComponent>(host);
            Assert.That(hostComponent.HostedGuardian, Is.EqualTo(guardian));
            Assert.That(hostComponent.GuardianContainer.Contains(guardian), Is.True);
            Assert.That(entMan.GetComponent<GuardianComponent>(guardian).Host, Is.EqualTo(host));
        });

        await pair.CleanReturnAsync();
    }
}
