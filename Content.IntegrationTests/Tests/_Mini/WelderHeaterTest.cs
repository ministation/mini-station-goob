// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class WelderHeaterTest
{
    [Test]
    public async Task ActiveWelderHeatsBeaker()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var mapData = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var entMan = server.EntMan;
        EntityUid user = default;
        EntityUid welder = default;
        EntityUid beaker = default;
        var emptyTemperatureBefore = 0f;
        var emptyTemperatureAfter = 0f;
        var heatedTemperatureBefore = 0f;
        var heatedTemperatureAfter = 0f;
        var emptyFuelBefore = FixedPoint2.Zero;
        var emptyFuelAfter = FixedPoint2.Zero;
        var heatedFuelBefore = FixedPoint2.Zero;
        var heatedFuelAfter = FixedPoint2.Zero;
        var emptyHandled = false;
        var heatedHandled = false;

        await server.WaitPost(() =>
        {
            user = entMan.SpawnEntity("MobHuman", mapData.GridCoords);
            welder = entMan.SpawnEntity("Welder", mapData.GridCoords);
            beaker = entMan.SpawnEntity("Beaker", mapData.GridCoords);

            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, welder), Is.True, "the user should hold the welder");

            var solutions = entMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var solutionEnt, out var solution), Is.True);

            var toggle = entMan.System<ItemToggleSystem>();
            Assert.That(toggle.TryActivate(welder), Is.True, "the welder should turn on");

            var tools = entMan.System<SharedToolSystem>();
            var welderComp = entMan.GetComponent<WelderComponent>(welder);

            // An empty beaker must not heat up or consume fuel.
            emptyTemperatureBefore = solution.Temperature;
            (emptyFuelBefore, _) = tools.GetWelderFuelAndCapacity(welder, welderComp);
            var emptyEv = CreateInteractEvent(entMan, user, welder, beaker);
            entMan.EventBus.RaiseLocalEvent(welder, emptyEv);
            emptyHandled = emptyEv.Handled;
            emptyTemperatureAfter = solution.Temperature;
            (emptyFuelAfter, _) = tools.GetWelderFuelAndCapacity(welder, welderComp);

            Assert.That(solutions.TryAddReagent(solutionEnt.Value, "Water", 50, out _), Is.True);

            heatedTemperatureBefore = solution.Temperature;
            (heatedFuelBefore, _) = tools.GetWelderFuelAndCapacity(welder, welderComp);
            var heatedEv = CreateInteractEvent(entMan, user, welder, beaker);
            entMan.EventBus.RaiseLocalEvent(welder, heatedEv);
            heatedHandled = heatedEv.Handled;
            heatedTemperatureAfter = solution.Temperature;
            (heatedFuelAfter, _) = tools.GetWelderFuelAndCapacity(welder, welderComp);
        });

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(emptyHandled, Is.True, "the welder heater should handle empty beakers");
                Assert.That(emptyTemperatureAfter, Is.EqualTo(emptyTemperatureBefore), "an empty beaker should not heat up");
                Assert.That(emptyFuelAfter, Is.EqualTo(emptyFuelBefore), "an empty beaker should not consume fuel");

                Assert.That(heatedHandled, Is.True, "the welder heater should handle the interaction");
                Assert.That(heatedTemperatureAfter, Is.GreaterThan(heatedTemperatureBefore), "the solution should get hotter");
                Assert.That(heatedTemperatureAfter, Is.LessThanOrEqualTo(500f), "the solution should not exceed the cap");
                Assert.That(heatedFuelAfter, Is.LessThan(heatedFuelBefore), "the welder should consume fuel");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static AfterInteractEvent CreateInteractEvent(
        IEntityManager entMan,
        EntityUid user,
        EntityUid welder,
        EntityUid beaker)
    {
        return new AfterInteractEvent(
            user,
            welder,
            beaker,
            entMan.GetComponent<TransformComponent>(beaker).Coordinates,
            true);
    }
}
