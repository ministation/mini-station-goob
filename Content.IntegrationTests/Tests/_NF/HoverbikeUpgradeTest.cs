// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._NF.Vehicle.EntitySystems;
using Content.Shared._NF.Vehicle.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Movement.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._NF;

[TestFixture]
public sealed class HoverbikeUpgradeTest
{
    [Test]
    public async Task HoverbikePartsAndSpeedUpgradeWork()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var map = await pair.CreateTestMap();
        var maps = server.System<SharedMapSystem>();
        var container = server.System<SharedContainerSystem>();
        var upgradeSystem = server.System<VehicleUpgradeSystem>();

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            maps.SetTile(grid, gridComp, new Vector2i(0, 0), map.Tile.Tile);
            var coords = new EntityCoordinates(grid, 0.5f, 0.5f);

            var bike = entMan.SpawnEntity("NFVehicleHoverbikeKeys", coords);
            var upgrade = entMan.GetComponent<VehicleUpgradeComponent>(bike);
            var move = entMan.GetComponent<MovementSpeedModifierComponent>(bike);
            var keySlot = entMan.GetComponent<ItemSlotsComponent>(bike).Slots["key_slot"];

            Assert.Multiple(() =>
            {
                Assert.That(keySlot.Item, Is.Not.Null, "hoverbike with key suffix must have a slotted key");
                Assert.That(upgrade.PartContainer, Is.Not.Null);
                Assert.That(upgrade.PartContainer.ContainedEntities.Count, Is.EqualTo(8));
                Assert.That(upgrade.CurrentSpeedModifier, Is.EqualTo(1f));
                Assert.That(move.SprintSpeedModifier, Is.EqualTo(1f));
            });

            // Swap all basic capacitors for advanced (tier 2) ones.
            foreach (var part in upgrade.PartContainer.ContainedEntities.ToArray())
            {
                container.RemoveEntity(bike, part);
                entMan.QueueDeleteEntity(part);
                var advanced = entMan.SpawnEntity("AdvancedCapacitorStockPart", coords);
                Assert.That(container.Insert(advanced, upgrade.PartContainer, force: true), Is.True);
            }

            upgradeSystem.UpdateParts((bike, upgrade));

            Assert.Multiple(() =>
            {
                Assert.That(upgrade.CurrentSpeedModifier, Is.EqualTo(1.35f).Within(0.001f));
                Assert.That(move.SprintSpeedModifier, Is.EqualTo(1.35f).Within(0.001f));
            });
        });

        await pair.CleanReturnAsync();
    }
}
