// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.ShipyardShop;
using Content.Server.Materials;
using Content.Server.Power.EntitySystems;
using Content.Server._Mini.ShipyardShop;
using Content.Server._NF.Shipyard.Systems;
using Content.Server.Shuttles.Systems;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Explosion.Components;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class ShipyardShopTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMiniShuttleMachineGunMk2
          parent: MiniShuttleMachineGun
          components:
          - type: ShuttleTurretTier
            tier: 2
        """;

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
            Assert.That(ShipyardShopSystem.GetRepairCost(20), Is.EqualTo(65));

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

    [Test]
    public void DamagePercentFormula()
    {
        Assert.Multiple(() =>
        {
            Assert.That(ShipyardShopSystem.GetDamagePercent(0, 0, 0), Is.Zero);
            Assert.That(ShipyardShopSystem.GetDamagePercent(50, 100, 10), Is.EqualTo(50));
            Assert.That(ShipyardShopSystem.GetDamagePercent(0, 100, 1), Is.EqualTo(1),
                "lamp or litter damage must still show at least 1%");
            Assert.That(ShipyardShopSystem.GetDamagePercent(300, 100, 10), Is.EqualTo(100));
            Assert.That(ShipyardShopSystem.GetDamagePercent(0, 0, 8), Is.EqualTo(8),
                "without blueprint hull data the raw repair estimate is shown");
        });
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
            Assert.That(state.Vessels[0].DamagePercent, Is.EqualTo(8),
                "a vessel without blueprint data falls back to its raw repair points");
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
            Assert.That(Descendants(widget!).OfType<Label>().Any(l => l.Text?.Contains("8%") == true), Is.True,
                "vessel damage must be rendered as a percentage");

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

    [Test]
    public async Task BuildStateReportsBlueprintDamagePercent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var resources = server.ResolveDependency<IResourceManager>();
        var owner = Guid.NewGuid();
        var directory = new ResPath($"/Shipyard/{owner:N}");
        var path = new ResPath($"/Shipyard/{owner:N}/Garden.yml");
        var damaged = string.Join("\n", new[]
        {
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: MapGrid",
            "    - type: StoredShipDamage",
            "      damage:",
            "        2:",
            "          Blunt: 10",
            "",
        });
        var intact = string.Join("\n", new[]
        {
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: MapGrid",
            "",
        });
        var missing = string.Join("\n", new[]
        {
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: MapGrid",
            "    - type: StoredShipDamage",
            "      missingParts: 50",
            "      structuralDamage: 250",
            "",
        });

        await server.WaitPost(() =>
        {
            resources.UserData.CreateDir(directory);
            using (var writer = resources.UserData.OpenWriteText(path))
                writer.Write(damaged);
        });

        await server.WaitAssertion(() =>
        {
            var owned = server.System<ShipyardSystem>()
                .BuildState(new ShipyardConsoleComponent(), owner, 1000, true, false)
                .Owned.Single(o => o.Vessel == "Garden");
            Assert.Multiple(() =>
            {
                Assert.That(owned.Damage, Is.EqualTo(10), "raw repair damage must stay unchanged");
                Assert.That(owned.RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(10)));
                Assert.That(owned.DamagePercent, Is.InRange(1, 100));
                Assert.That(owned.DamagePercent, Is.LessThan(10),
                    "10 hull points on a full blueprint must be a small percentage, not raw repair points");
            });
        });

        await server.WaitPost(() =>
        {
            using var writer = resources.UserData.OpenWriteText(path);
            writer.Write(intact);
        });

        await server.WaitAssertion(() =>
        {
            var owned = server.System<ShipyardSystem>()
                .BuildState(new ShipyardConsoleComponent(), owner, 1000, true, false)
                .Owned.Single(o => o.Vessel == "Garden");
            Assert.Multiple(() =>
            {
                Assert.That(owned.Damage, Is.Zero);
                Assert.That(owned.RepairCost, Is.Zero);
                Assert.That(owned.DamagePercent, Is.Zero, "an intact vessel shows no hull damage percent");
            });
        });

        await server.WaitPost(() =>
        {
            using var writer = resources.UserData.OpenWriteText(path);
            writer.Write(missing);
        });

        await server.WaitAssertion(() =>
        {
            var owned = server.System<ShipyardSystem>()
                .BuildState(new ShipyardConsoleComponent(), owner, 1000, true, false)
                .Owned.Single(o => o.Vessel == "Garden");
            Assert.Multiple(() =>
            {
                Assert.That(owned.Damage, Is.EqualTo(250), "structural repair estimate must stay unchanged");
                Assert.That(owned.RepairCost, Is.EqualTo(ShipyardShopSystem.GetRepairCost(250)));
                Assert.That(owned.DamagePercent, Is.InRange(1, 100));
                Assert.That(owned.DamagePercent, Is.GreaterThan(1),
                    "missing blueprint parts must contribute to the hull damage percent");
            });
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

    [Test]
    public void ArmamentUpgradeSequence()
    {
        var root = Parse("""
            grids: [1]
            entities:
            - proto: ""
              entities:
              - uid: 1
                components: [{type: MapGrid}]
            - proto: MiniShuttleMachineGun
              entities:
              - uid: 2
                components:
                - type: Transform
                  parent: 1
                  anchored: true
                  pos: 1.5,2.5
                  rot: 1.5
                - type: BasicEntityAmmoProvider
                  proto: BulletShuttleMachineGun
                  count: 37
                  capacity: 60
            - proto: MiniShuttleLaser
              entities:
              - uid: 3
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttleIon
              entities:
              - uid: 4
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttleGrenade
              entities:
              - uid: 5
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttleAutocannon
              entities:
              - uid: 6
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttleRailgun
              entities:
              - uid: 7
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttlePlasma
              entities:
              - uid: 8
                components: [{type: Transform, parent: 1}]
            - proto: MiniShuttleRocket
              entities:
              - uid: 9
                components: [{type: Transform, parent: 1}]
            """);

        var offer = ShipyardShopSystem.Quote(root, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(offer.ArmamentTier, Is.EqualTo(1));
            Assert.That(offer.ArmamentCount, Is.EqualTo(8), "all eight turret families must be counted");
            Assert.That(offer.ArmamentCost, Is.EqualTo(80_000), "8 turrets at 10000 credits for Mk II");
            Assert.That(offer.ArmamentValue, Is.Zero, "tier 1 turrets have no invested armament value");
        });

        bool Buy(ShipyardUpgrade kind, int tier, int price, MappingDataNode data)
        {
            var request = new ShipyardUpgradeRequestEvent("TestVessel", 0, kind, tier, price);
            return ShipyardShopSystem.ApplyUpgrade(data, ShipyardShopSystem.Quote(data, VesselSize.Small), request, out _);
        }

        Assert.That(Buy(ShipyardUpgrade.Armament, 3, 160_000, root), Is.False, "Mk III requires Mk II first");
        Assert.That(Buy(ShipyardUpgrade.Armament, 2, 79_999, root), Is.False, "wrong total price must be rejected");
        Assert.That(Buy(ShipyardUpgrade.Armament, 2, 80_000, root), Is.True);
        Assert.That(Buy(ShipyardUpgrade.Armament, 2, 80_000, root), Is.False, "already applied tier must be rejected");

        var tier2 = ShipyardShopSystem.Quote(root, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(tier2.ArmamentTier, Is.EqualTo(2));
            Assert.That(tier2.ArmamentCount, Is.EqualTo(8));
            Assert.That(tier2.ArmamentCost, Is.EqualTo(160_000), "8 turrets at 20000 credits for Mk III");
            Assert.That(tier2.ArmamentValue, Is.EqualTo(80_000));
        });

        foreach (var proto in new[]
                 {
                     "MiniShuttleMachineGun", "MiniShuttleLaser", "MiniShuttleIon", "MiniShuttleGrenade",
                     "MiniShuttleAutocannon", "MiniShuttleRailgun", "MiniShuttlePlasma", "MiniShuttleRocket",
                 })
        {
            var tierComponent = TurretComponent(root, proto, "ShuttleTurretTier");
            Assert.That(tierComponent, Is.Not.Null, $"{proto} must gain a tier component");
            Assert.That(TierValue(tierComponent!), Is.EqualTo(2), $"{proto} must be tier 2");
        }

        var machineTransform = TurretComponent(root, "MiniShuttleMachineGun", "Transform")!;
        Assert.Multiple(() =>
        {
            Assert.That(Field(machineTransform, "pos"), Is.EqualTo("1.5,2.5"));
            Assert.That(Field(machineTransform, "rot"), Is.EqualTo("1.5"));
            Assert.That(Field(machineTransform, "anchored"), Is.EqualTo("true"));
            Assert.That(TurretComponent(root, "MiniShuttleMachineGun", "BasicEntityAmmoProvider")!["count"], Is.Not.Null);
        });
        Assert.That(Field(TurretComponent(root, "MiniShuttleMachineGun", "BasicEntityAmmoProvider")!, "count"),
            Is.EqualTo("37"), "turret ammo count must be preserved");

        using (var writer = new StringWriter())
        {
            root.Write(writer);
            var reparsed = Parse(writer.ToString());
            var saved = ShipyardShopSystem.Quote(reparsed, VesselSize.Small);
            Assert.Multiple(() =>
            {
                Assert.That(saved.ArmamentTier, Is.EqualTo(2), "tier component must survive YAML round trip");
                Assert.That(saved.ArmamentCount, Is.EqualTo(8));
                Assert.That(saved.ArmamentCost, Is.EqualTo(160_000));
            });
        }

        Assert.That(Buy(ShipyardUpgrade.Armament, 3, 160_000, root), Is.True);
        var tier3 = ShipyardShopSystem.Quote(root, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(tier3.ArmamentTier, Is.EqualTo(3));
            Assert.That(tier3.ArmamentCost, Is.Zero, "maxed armament must not offer another tier");
            Assert.That(tier3.ArmamentValue, Is.EqualTo(240_000));
        });
        Assert.That(Buy(ShipyardUpgrade.Armament, 3, 160_000, root), Is.False, "maxed armament must be rejected");

        // Mixed tiers: only turrets below the next tier pay and upgrade.
        var mixed = Parse("""
            grids: [1]
            entities:
            - proto: ""
              entities:
              - uid: 1
                components: [{type: MapGrid}]
            - proto: MiniShuttleMachineGun
              entities:
              - uid: 2
                components:
                - type: Transform
                  parent: 1
                - type: ShuttleTurretTier
                  tier: 2
            - proto: MiniShuttleLaser
              entities:
              - uid: 3
                components: [{type: Transform, parent: 1}]
            """);
        var mixedOffer = ShipyardShopSystem.Quote(mixed, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(mixedOffer.ArmamentTier, Is.EqualTo(1), "minimum tier is the offer tier");
            Assert.That(mixedOffer.ArmamentCount, Is.EqualTo(2));
            Assert.That(mixedOffer.ArmamentCost, Is.EqualTo(10_000), "only the tier 1 turret needs Mk II");
            Assert.That(mixedOffer.ArmamentValue, Is.EqualTo(10_000));
        });
        Assert.That(Buy(ShipyardUpgrade.Armament, 2, 20_000, mixed), Is.False, "wrong mixed price must be rejected");
        Assert.That(Buy(ShipyardUpgrade.Armament, 2, 10_000, mixed), Is.True);
        var mixedTier2 = ShipyardShopSystem.Quote(mixed, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(mixedTier2.ArmamentTier, Is.EqualTo(2));
            Assert.That(mixedTier2.ArmamentCost, Is.EqualTo(40_000), "both turrets then need Mk III");
            Assert.That(mixedTier2.ArmamentValue, Is.EqualTo(20_000));
        });

        // No turrets means no armament offer.
        var empty = Parse("""
            entities:
            - proto: ""
              entities:
              - uid: 1
                components: [{type: MapGrid}]
            """);
        var emptyOffer = ShipyardShopSystem.Quote(empty, VesselSize.Small);
        Assert.Multiple(() =>
        {
            Assert.That(emptyOffer.ArmamentTier, Is.Zero);
            Assert.That(emptyOffer.ArmamentCount, Is.Zero);
            Assert.That(emptyOffer.ArmamentCost, Is.Zero);
            Assert.That(Buy(ShipyardUpgrade.Armament, 1, 0, empty), Is.False);
        });
    }

    [Test]
    public async Task ArmamentTierUpdatesLiveTurretsAndClientSprites()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var serverEntMan = server.ResolveDependency<IEntityManager>();
        var clientEntMan = client.ResolveDependency<IEntityManager>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        var turretProtos = new[]
        {
            "MiniShuttleMachineGun", "MiniShuttleLaser", "MiniShuttleIon", "MiniShuttleGrenade",
            "MiniShuttleAutocannon", "MiniShuttleRailgun", "MiniShuttlePlasma", "MiniShuttleRocket",
        };
        var weaponStates = new[]
        {
            "machinegun", "laser", "ion", "grenade", "autocannon", "railgun", "plasma", "rocket",
        };
        var baseProjectiles = new string?[]
        {
            "BulletShuttleMachineGun", "BulletShuttleLaser", "BulletShuttleIon",
            null, // Grenade launcher fires ordinary grenade cartridges; its tiers scale the spawned grenade.
            "BulletShuttleAutocannon", "BulletShuttleRailgun", "BulletShuttlePlasma", "BulletGrenadeShuttleRocket",
        };

        var uids = new EntityUid[turretProtos.Length];
        var netUids = new NetEntity[turretProtos.Length];
        await server.WaitPost(() =>
        {
            var xform = server.System<SharedTransformSystem>();
            var mapSys = server.System<SharedMapSystem>();
            var gridComp = serverEntMan.GetComponent<MapGridComponent>(grid);
            for (var x = 0; x <= 10; x++)
                mapSys.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);

            for (var i = 0; i < turretProtos.Length; i++)
            {
                var uid = serverEntMan.SpawnEntity(turretProtos[i], new EntityCoordinates(grid, 1.5f + i, 0.5f));
                xform.AnchorEntity(uid);
                uids[i] = uid;
                netUids[i] = serverEntMan.GetNetEntity(uid);
            }
        });

        await pair.RunTicksSync(10);

        var baseStates = new string[turretProtos.Length];
        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            for (var i = 0; i < turretProtos.Length; i++)
            {
                var uid = clientEntMan.GetEntity(netUids[i]);
                var sprite = clientEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(spriteSys.LayerMapTryGet((uid, sprite), "barrel", out var barrelLayer, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer).Name, Is.EqualTo(weaponStates[i]));
                baseStates[i] = spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name;
                Assert.That(baseStates[i], Does.StartWith("base"));
            }
        });

        var tierSystem = server.System<ShuttleTurretTierSystem>();
        var batteries = server.System<BatterySystem>();
        var materialStorage = server.System<MaterialStorageSystem>();
        var appearance = server.System<SharedAppearanceSystem>();

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < uids.Length; i++)
                Assert.That(AmmoProto(serverEntMan, uids[i]), Is.EqualTo(baseProjectiles[i]));

            // Set recognizable turret state that the upgrade must not reset.
            serverEntMan.GetComponent<BasicEntityAmmoProviderComponent>(uids[0]).Count = 11;
            serverEntMan.GetComponent<RechargeBasicEntityAmmoComponent>(uids[0]).NextCharge = null;
            batteries.SetCharge((uids[1], serverEntMan.GetComponent<BatteryComponent>(uids[1])), 1500f);
            batteries.SetCharge((uids[2], serverEntMan.GetComponent<BatteryComponent>(uids[2])), 2500f);
            var plasmaStorage = serverEntMan.GetComponent<MaterialStorageComponent>(uids[6]);
            Assert.That(materialStorage.TryChangeMaterialAmount(uids[6], "Plasma", -2360, plasmaStorage), Is.True);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(tierSystem.UpgradeGrid(grid, 2), Is.EqualTo(8));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < uids.Length; i++)
            {
                Assert.That(serverEntMan.GetComponent<ShuttleTurretTierComponent>(uids[i]).Tier, Is.EqualTo(2));
                Assert.That(appearance.TryGetData<int>(uids[i], ShuttleTurretTierVisuals.Tier, out var tier), Is.True);
                Assert.That(tier, Is.EqualTo(2));
                if (baseProjectiles[i] is { } baseProjectile)
                    Assert.That(AmmoProto(serverEntMan, uids[i]), Is.EqualTo($"{baseProjectile}Mk2"));
            }

            Assert.That(serverEntMan.GetComponent<BasicEntityAmmoProviderComponent>(uids[0]).Count, Is.EqualTo(11));
            Assert.That(batteries.GetCharge((uids[1], serverEntMan.GetComponent<BatteryComponent>(uids[1]))), Is.EqualTo(1500f).Within(0.01f));
            Assert.That(batteries.GetCharge((uids[2], serverEntMan.GetComponent<BatteryComponent>(uids[2]))), Is.EqualTo(2500f).Within(0.01f));
            Assert.That(serverEntMan.GetComponent<MaterialStorageComponent>(uids[6]).Storage["Plasma"], Is.EqualTo(640));
        });

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            for (var i = 0; i < turretProtos.Length; i++)
            {
                var uid = clientEntMan.GetEntity(netUids[i]);
                var sprite = clientEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(spriteSys.LayerMapTryGet((uid, sprite), "barrel", out var barrelLayer, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer).Name,
                    Is.EqualTo($"{weaponStates[i]}-2"));
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name, Is.EqualTo($"{baseStates[i]}-2"));
            }
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(tierSystem.UpgradeGrid(grid, 3), Is.EqualTo(8));
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < uids.Length; i++)
            {
                Assert.That(serverEntMan.GetComponent<ShuttleTurretTierComponent>(uids[i]).Tier, Is.EqualTo(3));
                if (baseProjectiles[i] is { } baseProjectile)
                    Assert.That(AmmoProto(serverEntMan, uids[i]), Is.EqualTo($"{baseProjectile}Mk3"));
            }
        });

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            for (var i = 0; i < turretProtos.Length; i++)
            {
                var uid = clientEntMan.GetEntity(netUids[i]);
                var sprite = clientEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(spriteSys.LayerMapTryGet((uid, sprite), "barrel", out var barrelLayer, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer).Name,
                    Is.EqualTo($"{weaponStates[i]}-3"));
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name, Is.EqualTo($"{baseStates[i]}-3"));
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StartupAppliesSavedTurretTier()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var appearance = server.System<SharedAppearanceSystem>();
        var map = await pair.CreateTestMap();
        EntityUid upgraded = default;
        EntityUid stock = default;
        await server.WaitPost(() =>
        {
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            upgraded = entMan.SpawnEntity("TestMiniShuttleMachineGunMk2", coords);
            stock = entMan.SpawnEntity("MiniShuttleMachineGun", coords);
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ShuttleTurretTierComponent>(upgraded).Tier, Is.EqualTo(2));
                Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(upgraded).Proto?.Id,
                    Is.EqualTo("BulletShuttleMachineGunMk2"), "saved tier must select the Mk II projectile on startup");
                Assert.That(appearance.TryGetData<int>(upgraded, ShuttleTurretTierVisuals.Tier, out var tier), Is.True);
                Assert.That(tier, Is.EqualTo(2));
                Assert.That(entMan.HasComponent<ShuttleTurretTierComponent>(stock), Is.False,
                    "tier 1 turrets keep the old save shape without a tier component");
                Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(stock).Proto?.Id,
                    Is.EqualTo("BulletShuttleMachineGun"), "tier 1 turrets keep the base projectile");
                Assert.That(appearance.TryGetData<int>(stock, ShuttleTurretTierVisuals.Tier, out var stockTier), Is.True);
                Assert.That(stockTier, Is.EqualTo(1));
            });
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TierProjectilePrototypesScaleDamageAndEffects()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();
        var families = new (string Base, string Mk2, string Mk3)[]
        {
            ("BulletShuttleMachineGun", "BulletShuttleMachineGunMk2", "BulletShuttleMachineGunMk3"),
            ("BulletShuttleLaser", "BulletShuttleLaserMk2", "BulletShuttleLaserMk3"),
            ("BulletShuttleIon", "BulletShuttleIonMk2", "BulletShuttleIonMk3"),
            ("BulletShuttleAutocannon", "BulletShuttleAutocannonMk2", "BulletShuttleAutocannonMk3"),
            ("BulletShuttleRailgun", "BulletShuttleRailgunMk2", "BulletShuttleRailgunMk3"),
            ("BulletShuttlePlasma", "BulletShuttlePlasmaMk2", "BulletShuttlePlasmaMk3"),
            ("BulletGrenadeShuttleRocket", "BulletGrenadeShuttleRocketMk2", "BulletGrenadeShuttleRocketMk3"),
        };

        await server.WaitAssertion(() =>
        {
            foreach (var (baseId, mk2Id, mk3Id) in families)
            {
                var baseProto = protoMan.Index<EntityPrototype>(baseId);
                var mk2Proto = protoMan.Index<EntityPrototype>(mk2Id);
                var mk3Proto = protoMan.Index<EntityPrototype>(mk3Id);
                Assert.That(baseProto.TryGetComponent<ProjectileComponent>(out var baseProj, compFact), Is.True, baseId);
                Assert.That(mk2Proto.TryGetComponent<ProjectileComponent>(out var mk2Proj, compFact), Is.True, mk2Id);
                Assert.That(mk3Proto.TryGetComponent<ProjectileComponent>(out var mk3Proj, compFact), Is.True, mk3Id);
                Assert.That(mk2Proj!.Damage.DamageDict.Keys, Is.EquivalentTo(baseProj!.Damage.DamageDict.Keys), mk2Id);
                Assert.That(mk3Proj!.Damage.DamageDict.Keys, Is.EquivalentTo(baseProj.Damage.DamageDict.Keys), mk3Id);
                foreach (var (type, value) in baseProj.Damage.DamageDict)
                {
                    Assert.That(mk2Proj.Damage.DamageDict[type].Float(),
                        Is.EqualTo(value.Float() * 1.25f).Within(0.001f), $"{mk2Id} {type}");
                    Assert.That(mk3Proj.Damage.DamageDict[type].Float(),
                        Is.EqualTo(value.Float() * 1.5f).Within(0.001f), $"{mk3Id} {type}");
                }

                Assert.That(mk2Proj.Damage.ArmorPenetration,
                    Is.EqualTo(baseProj.Damage.ArmorPenetration).Within(0.001f), mk2Id);
                Assert.That(mk3Proj.Damage.ArmorPenetration,
                    Is.EqualTo(baseProj.Damage.ArmorPenetration).Within(0.001f), mk3Id);

                var hasExplosive = baseProto.TryGetComponent<ExplosiveComponent>(out var baseExplosive, compFact);
                Assert.That(mk2Proto.TryGetComponent<ExplosiveComponent>(out var mk2Explosive, compFact),
                    Is.EqualTo(hasExplosive), mk2Id);
                Assert.That(mk3Proto.TryGetComponent<ExplosiveComponent>(out var mk3Explosive, compFact),
                    Is.EqualTo(hasExplosive), mk3Id);
                if (hasExplosive)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(mk2Explosive!.ExplosionType, Is.EqualTo(baseExplosive!.ExplosionType), mk2Id);
                        Assert.That(mk3Explosive!.ExplosionType, Is.EqualTo(baseExplosive!.ExplosionType), mk3Id);
                        Assert.That(mk2Explosive.IntensitySlope, Is.EqualTo(baseExplosive!.IntensitySlope).Within(0.001f), mk2Id);
                        Assert.That(mk3Explosive.IntensitySlope, Is.EqualTo(baseExplosive!.IntensitySlope).Within(0.001f), mk3Id);
                        Assert.That(mk2Explosive.TotalIntensity,
                            Is.EqualTo(baseExplosive!.TotalIntensity * 1.25f).Within(0.001f), mk2Id);
                        Assert.That(mk3Explosive.TotalIntensity,
                            Is.EqualTo(baseExplosive!.TotalIntensity * 1.5f).Within(0.001f), mk3Id);
                        Assert.That(mk2Explosive.MaxIntensity,
                            Is.EqualTo(baseExplosive!.MaxIntensity * 1.25f).Within(0.001f), mk2Id);
                        Assert.That(mk3Explosive.MaxIntensity,
                            Is.EqualTo(baseExplosive!.MaxIntensity * 1.5f).Within(0.001f), mk3Id);
                    });
                }

                var hasEmp = baseProto.TryGetComponent<EmpOnTriggerComponent>(out var baseEmp, compFact);
                Assert.That(mk2Proto.TryGetComponent<EmpOnTriggerComponent>(out var mk2Emp, compFact),
                    Is.EqualTo(hasEmp), mk2Id);
                Assert.That(mk3Proto.TryGetComponent<EmpOnTriggerComponent>(out var mk3Emp, compFact),
                    Is.EqualTo(hasEmp), mk3Id);
                if (hasEmp)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(mk2Emp!.Range, Is.EqualTo(baseEmp!.Range), mk2Id);
                        Assert.That(mk3Emp!.Range, Is.EqualTo(baseEmp!.Range), mk3Id);
                        Assert.That(mk2Emp.DisableDuration, Is.EqualTo(baseEmp!.DisableDuration), mk2Id);
                        Assert.That(mk3Emp.DisableDuration, Is.EqualTo(baseEmp!.DisableDuration), mk3Id);
                        Assert.That(mk2Emp.EnergyConsumption, Is.EqualTo(baseEmp!.EnergyConsumption), mk2Id);
                        Assert.That(mk3Emp.EnergyConsumption, Is.EqualTo(baseEmp!.EnergyConsumption), mk3Id);
                    });
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LobbyTabShowsArmamentOffer()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var resources = server.ResolveDependency<IResourceManager>();
        var owner = pair.Player!.UserId.UserId;
        var directory = new ResPath($"/Shipyard/{owner:N}");
        var path = new ResPath($"/Shipyard/{owner:N}/Garden.yml");
        var saved = string.Join("\n", new[]
        {
            "entities:",
            "- proto: \"\"",
            "  entities:",
            "  - uid: 1",
            "    components:",
            "    - type: MapGrid",
            "- proto: MiniShuttleMachineGun",
            "  entities:",
            "  - uid: 2",
            "    components:",
            "    - type: Transform",
            "      parent: 1",
            "- proto: MiniShuttleLaser",
            "  entities:",
            "  - uid: 3",
            "    components:",
            "    - type: Transform",
            "      parent: 1",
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

        for (var i = 0; i < 60 && ui.State?.Vessels.Any(v => v.Vessel == "Garden") != true; i++)
            await pair.RunTicksSync(1);

        await client.WaitAssertion(() =>
        {
            var state = ui.State;
            Assert.That(state, Is.Not.Null);
            var entry = state!.Vessels.Single(v => v.Vessel == "Garden");
            Assert.Multiple(() =>
            {
                Assert.That(entry.ArmamentTier, Is.EqualTo(1));
                Assert.That(entry.ArmamentCount, Is.EqualTo(2));
                Assert.That(entry.ArmamentCost, Is.EqualTo(20_000));
            });

            var buttons = Descendants(widget!).OfType<Button>().ToArray();
            Assert.That(buttons, Has.Length.EqualTo(3), "refresh, shield and armament upgrades");
            Assert.That(buttons.Any(b => Descendants(b).OfType<Label>().Any(l => l.Text?.Contains("20000") == true)),
                Is.True,
                "armament upgrade button must show the total cost");
            Assert.That(buttons.Any(b => Descendants(b).OfType<Label>().Any(l => l.Text?.Contains("50000") == true)),
                Is.True,
                "shield upgrade button must still be offered");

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

    private static string? AmmoProto(IEntityManager entMan, EntityUid uid)
    {
        if (entMan.TryGetComponent<BasicEntityAmmoProviderComponent>(uid, out var basic))
            return basic.Proto?.Id;
        if (entMan.TryGetComponent<BatteryAmmoProviderComponent>(uid, out var battery))
            return battery.Prototype.Id;
        if (entMan.TryGetComponent<MaterialAmmoProviderComponent>(uid, out var material))
            return material.Proto.Id;
        return null;
    }

    private static MappingDataNode? TurretComponent(MappingDataNode root, string proto, string type)
    {
        foreach (MappingDataNode group in root.Get<SequenceDataNode>("entities"))
        {
            if (!group.TryGet<ValueDataNode>("proto", out var protoNode) || protoNode.Value != proto)
                continue;
            foreach (MappingDataNode entity in group.Get<SequenceDataNode>("entities"))
            foreach (MappingDataNode component in entity.Get<SequenceDataNode>("components"))
            {
                if (component.TryGet<ValueDataNode>("type", out var typeNode) && typeNode.Value == type)
                    return component;
            }
        }

        return null;
    }

    private static string Field(MappingDataNode component, string key) =>
        component.Get<ValueDataNode>(key).Value;

    private static int TierValue(MappingDataNode component) =>
        int.Parse(Field(component, "tier"), System.Globalization.CultureInfo.InvariantCulture);
}
