// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Server._Mini.ShipyardShop;
using Content.Server.Shuttles.Components;
using Content.Server.VendingMachines;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Construction.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.VendingMachines;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class EnginePrototypesTest
{
    [Test]
    public async Task TieredEnginesUpgradeGridAndAreSoldAtTradeMall()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var appearance = server.System<SharedAppearanceSystem>();
        var maps = server.System<SharedMapSystem>();
        var vending = server.System<VendingMachineSystem>();

        var inventory = protoMan.Index<VendingMachineInventoryPrototype>("FlatpackVendInventory");
        Assert.Multiple(() =>
        {
            Assert.That(protoMan.HasIndex<EntityPrototype>("ThrusterTier2"), Is.True);
            Assert.That(protoMan.HasIndex<EntityPrototype>("ThrusterTier3"), Is.True);
            Assert.That(inventory.StartingInventory.ContainsKey("ThrusterTier2Flatpack"), Is.True,
                "FlatpackVend must sell the tier 2 engine");
            Assert.That(inventory.StartingInventory.ContainsKey("ThrusterTier3Flatpack"), Is.True,
                "FlatpackVend must sell the tier 3 engine");
            Assert.That(vending.GetVendPrice("FlatpackVendInventory", "ThrusterTier2Flatpack"), Is.EqualTo(20_000));
            Assert.That(vending.GetVendPrice("FlatpackVendInventory", "ThrusterTier3Flatpack"), Is.EqualTo(45_000));
        });

        await server.WaitAssertion(() =>
        {
            var grid = map.Grid.Owner;
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            for (var x = 0; x <= 5; x++)
                maps.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);

            var shuttle = entMan.EnsureComponent<ShuttleComponent>(grid);
            shuttle.BaseMaxLinearVelocity = 20f;
            // Known raw thrust makes the tier handling multiplier easy to verify.
            shuttle.LinearThrust[0] = 100f;
            shuttle.AngularThrust = 100f;

            var thruster = entMan.SpawnEntity("Thruster", new EntityCoordinates(grid, 0.5f, 0.5f));
            var tier2 = entMan.SpawnEntity("ThrusterTier2", new EntityCoordinates(grid, 1.5f, 0.5f));
            var tier2Flatpack = entMan.SpawnEntity("ThrusterTier2Flatpack", new EntityCoordinates(grid, 2.5f, 0.5f));
            var tier3Flatpack = entMan.SpawnEntity("ThrusterTier3Flatpack", new EntityCoordinates(grid, 3.5f, 0.5f));

            var standard = entMan.GetComponent<ThrusterComponent>(thruster);
            var improved = entMan.GetComponent<ThrusterComponent>(tier2);
            var drive = entMan.GetComponent<ShipyardDriveComponent>(grid);
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<TransformComponent>(tier2).Anchored, Is.True,
                    "thruster must anchor on a floor tile");
                Assert.That(improved.Thrust, Is.GreaterThan(standard.Thrust));
                Assert.That(drive.Tier, Is.EqualTo(2), "Anchoring a tier 2 engine must raise the grid engine tier");
                Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(drive.Speed));
                Assert.That(drive.Maneuverability, Is.EqualTo(1.25f));
                Assert.That(shuttle.DriveManeuverability, Is.EqualTo(drive.Maneuverability));
                Assert.That(shuttle.Maneuverability,
                    Is.EqualTo(ShuttleComponent.BaseManeuverability * drive.Maneuverability).Within(0.0001f),
                    "tier 2 must raise shuttle handling");
                Assert.That(shuttle.MaxAngularVelocity,
                    Is.EqualTo(ShuttleComponent.BaseMaxAngularVelocity * drive.Maneuverability).Within(0.0001f));
                Assert.That(shuttle.AngularThrust, Is.GreaterThan(0f));
                Assert.That(shuttle.GetAngularThrust(),
                    Is.EqualTo(shuttle.AngularThrust * shuttle.Maneuverability).Within(0.0001f));
                Assert.That(shuttle.LinearThrust.Sum(), Is.GreaterThan(0f));
                Assert.That(Enumerable.Range(0, shuttle.LinearThrust.Length).Sum(i => shuttle.GetLinearThrust(i)),
                    Is.EqualTo(shuttle.LinearThrust.Sum() * shuttle.Maneuverability).Within(0.0001f));
                Assert.That(entMan.GetComponent<FlatpackComponent>(tier2Flatpack).Entity,
                    Is.EqualTo(new EntProtoId("ThrusterTier2")));
                Assert.That(entMan.GetComponent<FlatpackComponent>(tier3Flatpack).Entity,
                    Is.EqualTo(new EntProtoId("ThrusterTier3")));
            });

            AssertTierAppearance(appearance, thruster, 2);
            AssertTierAppearance(appearance, tier2, 2);

            var tier3 = entMan.SpawnEntity("ThrusterTier3", new EntityCoordinates(grid, 4.5f, 0.5f));
            var lateThruster = entMan.SpawnEntity("Thruster", new EntityCoordinates(grid, 5.5f, 0.5f));
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ThrusterComponent>(tier3).Thrust, Is.GreaterThan(improved.Thrust));
                Assert.That(drive.Tier, Is.EqualTo(3), "A tier 3 engine must raise the grid tier");
                Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(drive.Speed));
                Assert.That(drive.Maneuverability, Is.EqualTo(1.5f));
                Assert.That(shuttle.DriveManeuverability, Is.EqualTo(drive.Maneuverability));
                Assert.That(shuttle.MaxAngularVelocity,
                    Is.EqualTo(ShuttleComponent.BaseMaxAngularVelocity * drive.Maneuverability).Within(0.0001f),
                    "tier 3 must raise the angular velocity cap");
                Assert.That(shuttle.GetAngularThrust(),
                    Is.EqualTo(shuttle.AngularThrust * shuttle.Maneuverability).Within(0.0001f));
                Assert.That(Enumerable.Range(0, shuttle.LinearThrust.Length).Sum(i => shuttle.GetLinearThrust(i)),
                    Is.EqualTo(shuttle.LinearThrust.Sum() * shuttle.Maneuverability).Within(0.0001f));
            });
            AssertTierAppearance(appearance, tier2, 3);
            AssertTierAppearance(appearance, tier3, 3);
            AssertTierAppearance(appearance, lateThruster, 3);

            // A tier 1 engine must never lower an upgraded grid's tier or speed.
            Assert.That(drive.Tier, Is.EqualTo(3), "A tier 1 engine must not downgrade the grid tier");
            Assert.That(shuttle.BaseMaxLinearVelocity, Is.EqualTo(drive.Speed));
        });

        var root = Parse("""
            grids: [1]
            entities:
            - proto: ""
              entities:
              - uid: 1
                components: [{type: MapGrid}]
            - proto: Thruster
              entities:
              - uid: 2
                components: [{type: Transform, parent: 1}]
            - proto: ThrusterTier2
              entities:
              - uid: 3
                components: [{type: Transform, parent: 1}]
            - proto: ThrusterTier3
              entities:
              - uid: 4
                components: [{type: Transform, parent: 1}]
            """);
        var offer = ShipyardShopSystem.Quote(root, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(offer.EngineCount, Is.EqualTo(3), "Tier 2 and 3 engines must count as installed engines");
            Assert.That(offer.EngineCost, Is.EqualTo(15_000));
        });

        await pair.CleanReturnAsync();
    }

    private static void AssertTierAppearance(SharedAppearanceSystem appearance, EntityUid uid, int expected)
    {
        Assert.That(appearance.TryGetData<int>(uid, ThrusterVisualState.EngineTier, out var tier), Is.True,
            "thruster must publish an engine tier");
        Assert.That(tier, Is.EqualTo(expected));
    }

    private static MappingDataNode Parse(string text)
    {
        using var reader = new StringReader(text);
        var document = DataNodeParser.ParseYamlStream(reader).First();
        return (MappingDataNode) document.Root;
    }
}
