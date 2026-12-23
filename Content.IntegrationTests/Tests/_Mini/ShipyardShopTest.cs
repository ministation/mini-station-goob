// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Client._Mini.ShipyardShop;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared._Mini.ShipyardShop;
using Robust.Shared.ContentPack;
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

        for (var i = 0; i < 60 && ui.State == null; i++)
            await pair.RunTicksSync(1);

        await client.WaitAssertion(() =>
        {
            var state = ui.State;
            Assert.That(state, Is.Not.Null, "the lobby shipyard must receive its server state");
            Assert.That(state!.Vessels, Has.Count.EqualTo(1));
            Assert.That(state.Vessels[0].Vessel, Is.EqualTo("TestVessel"));
            Assert.That(state.Vessels[0].Damage, Is.EqualTo(8));
            Assert.That(state.Vessels[0].RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(8)));
            widget!.Dispose();
            widget = null;
        });

        await server.WaitPost(() =>
        {
            if (resources.UserData.Exists(directory))
                resources.UserData.Delete(directory);
        });

        await pair.CleanReturnAsync();
    }
}
