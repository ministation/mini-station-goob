// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Changeling.Components;
using Content.Goobstation.Shared.Changeling.Systems;
using Content.Goobstation.Shared.Overlays;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Goobstation.Changeling;

/// <summary>
/// Darkness adaption removes the night-vision toggle because the ability controls the overlay itself.
/// Removing the ability must not try to detach that action a second time during component shutdown.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedDarknessAdaptionSystem))]
public sealed class DarknessAdaptionSystemTest
{
    [Test]
    public async Task ShutdownAfterNightVisionActionRemovedDoesNotLogError()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();

        EntityUid mob = default;
        await server.WaitPost(() =>
        {
            mob = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.EntMan.AddComponent<NightVisionComponent>(mob);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var nightVision = server.EntMan.GetComponent<NightVisionComponent>(mob);
            Assert.That(nightVision.ToggleActionEntity, Is.Not.Null,
                "the test setup must grant the night-vision toggle");
        });

        await server.WaitPost(() => server.EntMan.AddComponent<DarknessAdaptionComponent>(mob));
        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            var nightVision = server.EntMan.GetComponent<NightVisionComponent>(mob);
            Assert.That(nightVision.ToggleActionEntity, Is.Null,
                "darkness adaption must clear the reference to the action it detached");
        });

        await server.WaitPost(() => server.EntMan.RemoveComponent<DarknessAdaptionComponent>(mob));

        // Deferred night-vision removal runs on the next tick; an error logged there fails the test.
        await server.WaitRunTicks(2);

        await pair.CleanReturnAsync();
    }
}
