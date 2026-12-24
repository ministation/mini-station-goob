// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.ShipyardShop;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class ShipyardShopTest
{
    [Test]
    public async Task RepairsStoredShipDamageSnapshot()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        var shop = server.System<ShipyardShopSystem>();
        var yard = server.System<ShipyardSystem>();
        var owner = Guid.NewGuid();
        var directory = new ResPath($"/Shipyard/{owner:N}");
        var path = new ResPath($"/Shipyard/{owner:N}/TestVessel.yml");

        var saved = string.Join("\n", new[]
        {
            "meta:",
            "  format: 7",
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: MetaData",
            "      name: Test Vessel",
            "    - type: StoredShipDamage",
            "      damage:",
            "        2:",
            "          Blunt: 12.5",
            "        3:",
            "          Burn: 7.5",
            "        invalid:",
            "          Blunt: 40",
            "",
        });

        await server.WaitPost(() =>
        {
            resources.UserData.CreateDir(directory);
            using var writer = resources.UserData.OpenWriteText(path);
            writer.Write(saved);
        });

        await server.WaitAssertion(() =>
        {
            var files = yard.GetStoredShipFiles(owner);
            Assert.That(files.Any(f => f.Vessel == "TestVessel" && f.Slot == 0), Is.True,
                "the saved vessel must be listed in the hangar");

            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(saved)), Is.EqualTo(20.0));
            Assert.That(ShipyardShopSystem.GetRepairCost(20), Is.EqualTo(150));

            Assert.That(shop.TryRepairStoredShip(path), Is.True);
            Assert.That(resources.UserData.TryReadAllText(path, out var repaired), Is.True);
            Assert.That(repaired, Does.Not.Contain("StoredShipDamageComponent"));
            Assert.That(ShipyardShopSystem.GetStoredDamage(Parse(repaired)), Is.Zero,
                "a repaired vessel must load without saved damage");
            Assert.That(ShipyardShopSystem.GetRepairCost(0), Is.Zero);
        });

        await server.WaitPost(() =>
        {
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(VesselSize.Small, 1, 50000)]
    [TestCase(VesselSize.Medium, 1, 50000)]
    [TestCase(VesselSize.Large, 2, 150000)]
    public void UpgradeSequence(VesselSize size, int shieldTier, int shieldCost)
    {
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
              - uid: 3
                components: [{type: Transform, parent: 1, anchored: false}]
            - proto: SmallThruster
              entities:
              - uid: 4
                components: [{type: Transform, parent: 1}]
            - proto: Gyroscope
              entities:
              - uid: 5
                components: [{type: Transform, parent: 1}]
            """);

        bool Buy(ShipyardUpgrade kind, int tier, int price)
        {
            var request = new ShipyardUpgradeRequestEvent("TestVessel", 0, kind, tier, price);
            return ShipyardShopSystem.ApplyUpgrade(root, ShipyardShopSystem.Quote(root, size), request, out _);
        }

        Assert.That(ShipyardShopSystem.Quote(root, size).EngineCount, Is.EqualTo(2));
        Assert.That(Buy(ShipyardUpgrade.Engines, 3, 20000), Is.False);
        Assert.That(Buy(ShipyardUpgrade.Engines, 2, 5000), Is.False);
        Assert.That(Buy(ShipyardUpgrade.Engines, 2, 10000), Is.True);
        Assert.That(Buy(ShipyardUpgrade.Engines, 2, 10000), Is.False);
        Assert.That(Buy(ShipyardUpgrade.Shield, shieldTier, shieldCost), Is.True);
        Assert.That(Buy(ShipyardUpgrade.Shield, shieldTier, shieldCost), Is.False);
        Assert.That(Buy(ShipyardUpgrade.Engines, 3, 20000), Is.True);
        using var writer = new StringWriter();
        root.Write(writer);
        var saved = ShipyardShopSystem.Quote(Parse(writer.ToString()), size);
        Assert.That(saved.EngineTier, Is.EqualTo(3));
        Assert.That(saved.EngineCost, Is.Zero);
        Assert.That(saved.ShieldCost, Is.Zero);
    }

    private static MappingDataNode Parse(string text)
    {
        using var reader = new StringReader(text);
        var document = DataNodeParser.ParseYamlStream(reader).First();
        return (MappingDataNode) document.Root;
    }

    [Test]
    public async Task LobbyTabRequestsAndReceivesHangarState()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var resources = server.ResolveDependency<IResourceManager>();
        var owner = pair.Player!.UserId.UserId;
        var directory = new ResPath($"/Shipyard/{owner:N}");
        var path = new ResPath($"/Shipyard/{owner:N}/TestVessel.yml");
        var saved = string.Join("\n", new[]
        {
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: StoredShipDamage",
            "      damage:",
            "        2:",
            "          Blunt: 8",
            "",
        });

        await server.WaitPost(() =>
        {
            resources.UserData.CreateDir(directory);
            using var writer = resources.UserData.OpenWriteText(path);
            writer.Write(saved);
        });

        var ui = client.System<ShipyardShopUiSystem>();
        ShipyardShopWidget? widget = null;
        await client.WaitAssertion(() =>
        {
            widget = new ShipyardShopWidget(ui);
            widget.Activate();
        });

        // The client system is reused by the pool and may already hold an empty state from a previous
        // lobby-shop test, so wait for the fresh response that contains our saved vessel.
        for (var i = 0; i < 60 && ui.State?.Vessels.Any(v => v.Vessel == "TestVessel") != true; i++)
            await pair.RunTicksSync(1);

        await client.WaitAssertion(() =>
        {
            var state = ui.State;
            Assert.That(state, Is.Not.Null, "the lobby shipyard must receive its server state");
            Assert.That(state!.Vessels, Has.Count.EqualTo(1));
            Assert.That(state.Vessels[0].Vessel, Is.EqualTo("TestVessel"));
            Assert.That(state.Vessels[0].Damage, Is.EqualTo(8));
            Assert.That(state.Vessels[0].RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(8)));

            var size = new Vector2(720, 360);
            widget!.Measure(size);
            widget.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));
            var buttons = Descendants(widget).OfType<Button>().ToArray();
            Assert.That(buttons, Has.Length.EqualTo(2), "refresh and repair");
            foreach (var button in buttons)
            {
                Assert.That(button.Width, Is.GreaterThan(0f));
                Assert.That(button.GlobalRect.Right, Is.LessThanOrEqualTo(widget.GlobalRect.Right));
            }

            widget.Dispose();
            widget = null;
        });

        await server.WaitPost(() =>
        {
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (var child in parent.Children)
        {
            yield return child;
            foreach (var nested in Descendants(child))
                yield return nested;
        }
    }
}
