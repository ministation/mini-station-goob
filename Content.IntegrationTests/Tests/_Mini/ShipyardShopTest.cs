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
using Content.Server.Weapons.Ranged.Systems;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared._Mini.ShipyardShop;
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
        - type: entity
          id: TestMiniShuttleMachineGunLegacyMk2
          parent: MiniShuttleMachineGun
          components:
          - type: ShuttleTurretTier
            tier: 2
          - type: BasicEntityAmmoProvider
            proto: BulletShuttleMachineGunMk2
            capacity: 60
            count: 60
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
        var baseProjectiles = new[]
        {
            "BulletShuttleMachineGun", "BulletShuttleLaser", "BulletShuttleIon", "BulletGrenadeShuttleLauncher",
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

        await client.WaitAssertion(() =>
        {
            var spriteSys = client.System<SpriteSystem>();
            for (var i = 0; i < turretProtos.Length; i++)
            {
                var uid = clientEntMan.GetEntity(netUids[i]);
                var sprite = clientEntMan.GetComponent<SpriteComponent>(uid);
                Assert.That(spriteSys.LayerMapTryGet((uid, sprite), "barrel", out var barrelLayer, false), Is.True);
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer).Name, Is.EqualTo(weaponStates[i]));
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name, Is.EqualTo("base"));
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
            Assert.That(materialStorage.TryChangeMaterialAmount(uids[6], "Plasma", -360, plasmaStorage), Is.True);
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
                Assert.That(AmmoProto(serverEntMan, uids[i]), Is.EqualTo(baseProjectiles[i]),
                    "Mk II turrets must keep the base projectile type");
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
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name, Is.EqualTo("base-2"));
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
                Assert.That(AmmoProto(serverEntMan, uids[i]), Is.EqualTo(baseProjectiles[i]),
                    "Mk III turrets must keep the base projectile type");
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
                Assert.That(spriteSys.LayerGetRsiState((uid, sprite), barrelLayer - 1).Name, Is.EqualTo("base-3"));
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
        EntityUid legacy = default;
        EntityUid stock = default;
        await server.WaitPost(() =>
        {
            var coords = new EntityCoordinates(map.Grid.Owner, 0.5f, 0.5f);
            upgraded = entMan.SpawnEntity("TestMiniShuttleMachineGunMk2", coords);
            legacy = entMan.SpawnEntity("TestMiniShuttleMachineGunLegacyMk2", coords);
            stock = entMan.SpawnEntity("MiniShuttleMachineGun", coords);
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(entMan.GetComponent<ShuttleTurretTierComponent>(upgraded).Tier, Is.EqualTo(2));
                Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(upgraded).Proto?.Id,
                    Is.EqualTo("BulletShuttleMachineGun"), "saved tier must keep the base projectile on startup");
                Assert.That(entMan.GetComponent<ShuttleTurretTierComponent>(legacy).Tier, Is.EqualTo(2));
                Assert.That(entMan.GetComponent<BasicEntityAmmoProviderComponent>(legacy).Proto?.Id,
                    Is.EqualTo("BulletShuttleMachineGun"),
                    "legacy Mk2 projectile IDs must normalize to the base projectile on startup");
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
    public async Task TierUsesBaseProjectileAndScalesDamage()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();
        var gun = server.System<GunSystem>();
        var batteries = server.System<BatterySystem>();
        var tierSystem = server.System<ShuttleTurretTierSystem>();
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;

        var families = new (string Turret, string Projectile)[]
        {
            ("MiniShuttleMachineGun", "BulletShuttleMachineGun"),
            ("MiniShuttleLaser", "BulletShuttleLaser"),
            ("MiniShuttleIon", "BulletShuttleIon"),
            ("MiniShuttleGrenade", "BulletGrenadeShuttleLauncher"),
            ("MiniShuttleAutocannon", "BulletShuttleAutocannon"),
            ("MiniShuttleRailgun", "BulletShuttleRailgun"),
            ("MiniShuttlePlasma", "BulletShuttlePlasma"),
            ("MiniShuttleRocket", "BulletGrenadeShuttleRocket"),
        };

        var uids = new EntityUid[families.Length];
        await server.WaitPost(() =>
        {
            var mapSys = server.System<SharedMapSystem>();
            var xform = server.System<SharedTransformSystem>();
            var gridComp = entMan.GetComponent<MapGridComponent>(grid);
            for (var x = 0; x <= 20; x++)
                mapSys.SetTile(grid, gridComp, new Vector2i(x, 0), map.Tile.Tile);
            for (var i = 0; i < families.Length; i++)
            {
                uids[i] = entMan.SpawnEntity(families[i].Turret, new EntityCoordinates(grid, 1.5f + i, 0.5f));
                xform.AnchorEntity(uids[i]);
            }
        });
        await server.WaitRunTicks(2);

        var seen = new HashSet<EntityUid>();
        await server.WaitAssertion(() =>
        {
            var query = entMan.EntityQueryEnumerator<ProjectileComponent>();
            while (query.MoveNext(out var uid, out _))
                seen.Add(uid);
        });

        async Task<Dictionary<string, EntityUid>> FireAll()
        {
            var fired = new Dictionary<string, EntityUid>();
            await server.WaitAssertion(() =>
            {
                for (var i = 0; i < uids.Length; i++)
                {
                    if (entMan.TryGetComponent<BasicEntityAmmoProviderComponent>(uids[i], out var basic) &&
                        basic.Capacity is { } capacity)
                        gun.UpdateBasicEntityAmmoCount((uids[i], basic), capacity);
                    if (entMan.TryGetComponent<BatteryComponent>(uids[i], out var battery))
                        batteries.SetCharge((uids[i], battery), battery.MaxCharge);

                    var gunComp = entMan.GetComponent<GunComponent>(uids[i]);
                    gunComp.NextFire = TimeSpan.Zero;
                    var target = new EntityCoordinates(grid, 16.5f + i, 0.5f);
                    Assert.That(gun.AttemptShoot(uids[i], (uids[i], gunComp), target), Is.True,
                        $"{families[i].Turret} must fire");
                }

                var query = entMan.EntityQueryEnumerator<ProjectileComponent>();
                while (query.MoveNext(out var uid, out _))
                {
                    if (!seen.Add(uid))
                        continue;
                    var id = entMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID;
                    Assert.That(id, Is.Not.Null, "fired projectile must have a prototype");
                    Assert.That(fired.ContainsKey(id!), Is.False, $"only one shot per turret, duplicate {id}");
                    fired[id!] = uid;
                }
            });
            return fired;
        }

        void AssertTier(Dictionary<string, EntityUid> fired, float multiplier)
        {
            Assert.That(fired.Count, Is.EqualTo(families.Length), "all eight turrets must fire one projectile each");
            foreach (var (turret, projectileId) in families)
            {
                Assert.That(fired.TryGetValue(projectileId, out var projectile), Is.True,
                    $"{turret} must fire its base projectile {projectileId}");
                var baseProto = protoMan.Index<EntityPrototype>(projectileId);
                Assert.That(baseProto.TryGetComponent<ProjectileComponent>(out var baseProj, compFact), Is.True, projectileId);
                var proj = entMan.GetComponent<ProjectileComponent>(projectile);
                Assert.That(proj.Damage.DamageDict.Keys, Is.EquivalentTo(baseProj!.Damage.DamageDict.Keys), projectileId);
                foreach (var (type, value) in baseProj.Damage.DamageDict)
                {
                    Assert.That(proj.Damage.DamageDict[type].Float(),
                        Is.EqualTo(value.Float() * multiplier).Within(0.001f), $"{turret} {type}");
                }
                Assert.That(proj.Damage.ArmorPenetration,
                    Is.EqualTo(baseProj.Damage.ArmorPenetration).Within(0.001f), $"{turret} armor penetration");

                var hasExplosive = baseProto.TryGetComponent<ExplosiveComponent>(out var baseExplosive, compFact);
                Assert.That(entMan.TryGetComponent<ExplosiveComponent>(projectile, out var explosive),
                    Is.EqualTo(hasExplosive), $"{turret} explosive component");
                if (hasExplosive)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(explosive!.ExplosionType, Is.EqualTo(baseExplosive!.ExplosionType), turret);
                        Assert.That(explosive.IntensitySlope, Is.EqualTo(baseExplosive!.IntensitySlope).Within(0.001f), turret);
                        Assert.That(explosive.TotalIntensity,
                            Is.EqualTo(baseExplosive!.TotalIntensity * multiplier).Within(0.001f), $"{turret} total intensity");
                        Assert.That(explosive.MaxIntensity,
                            Is.EqualTo(baseExplosive!.MaxIntensity * multiplier).Within(0.001f), $"{turret} max intensity");
                    });
                }

                var hasEmp = baseProto.TryGetComponent<EmpOnTriggerComponent>(out var baseEmp, compFact);
                Assert.That(entMan.TryGetComponent<EmpOnTriggerComponent>(projectile, out var emp),
                    Is.EqualTo(hasEmp), $"{turret} EMP component");
                if (hasEmp)
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(emp!.Range, Is.EqualTo(baseEmp!.Range), turret);
                        Assert.That(emp.DisableDuration, Is.EqualTo(baseEmp!.DisableDuration), turret);
                        Assert.That(emp.EnergyConsumption, Is.EqualTo(baseEmp!.EnergyConsumption), turret);
                    });
                }
            }
        }

        var tier1Fired = await FireAll();
        AssertTier(tier1Fired, 1f);

        await server.WaitAssertion(() =>
        {
            Assert.That(tierSystem.UpgradeGrid(grid, 2), Is.EqualTo(families.Length), "Mk II must upgrade every turret");
        });
        var tier2Fired = await FireAll();
        AssertTier(tier2Fired, ShuttleTurretTiers.Mk2DamageMultiplier);

        await server.WaitAssertion(() =>
        {
            Assert.That(tierSystem.UpgradeGrid(grid, 3), Is.EqualTo(families.Length), "Mk III must upgrade every turret");
        });
        var tier3Fired = await FireAll();
        AssertTier(tier3Fired, ShuttleTurretTiers.Mk3DamageMultiplier);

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
            Assert.That(buttons.Any(b => b.Text.Contains("20000")), Is.True,
                "armament upgrade button must show the total cost");
            Assert.That(buttons.Any(b => b.Text.Contains("50000")), Is.True,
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
