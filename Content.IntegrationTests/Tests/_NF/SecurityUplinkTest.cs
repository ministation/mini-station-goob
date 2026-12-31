// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server._NF.Contraband.Components;
using Content.Server._NF.Security.Components;
using Content.Server.Store.Components;
using Content.Server.Store.Systems;
using Content.Shared._NF.Contraband;
using Content.Shared._NF.Contraband.BUI;
using Content.Shared._NF.Contraband.Components;
using Content.Shared._NF.Contraband.Events;
using Content.Shared.Contraband;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tag;
using Content.Shared.Timing;
using Content.Shared.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF;

/// <summary>
/// Checks the security uplink: Frontier Uplink Coins, job wiring, the catalogue
/// and the contraband exchange flow with the security pallet.
/// </summary>
[TestFixture]
public sealed class SecurityUplinkTest
{
    private static readonly ProtoId<CurrencyPrototype> FrontierUplinkCoin = "FrontierUplinkCoin";
    private const string PatrolHardsuit = "ClothingOuterHardsuitSecPatrol";
    private const string ExperimentalHardsuit = "ClothingOuterHardsuitSecExperimental";

    private static readonly ProtoId<StoreCategoryPrototype>[] SecurityCategories =
    {
        "UplinkSecurityHardsuits",
        "UplinkSecurityWeapons",
        "UplinkSecurityAmmo",
        "UplinkSecurityUtility",
        "UplinkSecurityExplosives",
        "UplinkSecurityMedical",
        "UplinkSecurityBundles",
    };

    // Job id, expected uplink id, whether the uplink sits in back storage instead of a pocket.
    private static readonly (string Job, string Uplink, bool InBackStorage)[] SecurityJobs =
    {
        ("HeadOfSecurity", "BaseSecurityUplinkRadioSheriff", false),
        ("Warden", "BaseSecurityUplinkRadioOfficer", false),
        ("WardenHelper", "BaseSecurityUplinkRadioWardenHelper", true),
        ("SecurityOfficer", "BaseSecurityUplinkRadioOfficer", false),
        ("SecurityCadet", "BaseSecurityUplinkRadioCadet", false),
        ("Detective", "BaseSecurityUplinkRadioCadet", false),
        ("Pilot", "BaseSecurityUplinkRadioOfficer", false),
        ("Brigmedic", "BaseSecurityUplinkRadioCadet", true),
    };

    private static int CountCoins(IEntityManager entMan, EntityUid gridUid)
    {
        var total = 0;
        var query = entMan.EntityQueryEnumerator<StackComponent, TransformComponent>();
        while (query.MoveNext(out _, out var stack, out var xform))
        {
            if (xform.GridUid == gridUid && stack.StackTypeId.Id == "FrontierUplinkCoin")
                total += stack.Count;
        }
        return total;
    }

    [Test]
    public async Task SecurityUplinkPrototypesAndJobsAreWired()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();

        await server.WaitAssertion(() =>
        {
            // Currency, stack and uplift radio variants.
            Assert.That(protoMan.HasIndex<CurrencyPrototype>(FrontierUplinkCoin), Is.True,
                "FrontierUplinkCoin currency must exist.");
            Assert.That(protoMan.HasIndex<StackPrototype>("FrontierUplinkCoin"), Is.True,
                "FrontierUplinkCoin stack must exist.");

            var radios = new (string Id, float Balance)[]
            {
                ("BaseSecurityUplinkRadio", 0f),
                ("BaseSecurityUplinkRadioCadet", 10f),
                ("BaseSecurityUplinkRadioOfficer", 15f),
                ("BaseSecurityUplinkRadioSheriff", 20f),
                ("BaseSecurityUplinkRadioDebug", 99999f),
                ("BaseSecurityUplinkRadioWardenHelper", 20f),
            };
            foreach (var (id, balance) in radios)
            {
                Assert.That(protoMan.TryIndex<EntityPrototype>(id, out var proto), Is.True, $"Uplink {id} must exist.");
                Assert.That(proto!.TryGetComponent<StoreComponent>(out var store, compFact), Is.True,
                    $"Uplink {id} must have a Store component.");
                Assert.Multiple(() =>
                {
                    Assert.That(store!.CurrencyWhitelist, Does.Contain(FrontierUplinkCoin),
                        $"Uplink {id} must accept Frontier Uplink Coins.");
                    Assert.That(store.Balance[FrontierUplinkCoin].Float(), Is.EqualTo(balance),
                        $"Uplink {id} must start with {balance} FUC.");
                });
                Assert.That(proto.TryGetComponent<TagComponent>(out var tags, compFact), Is.True);
                Assert.That(tags!.Tags.Any(t => t.Id == "SecurityUplink"), Is.True, $"Uplink {id} must carry the SecurityUplink tag.");
                Assert.That(proto.TryGetComponent<ActivatableUIComponent>(out _, compFact), Is.True,
                    $"Uplink {id} must be openable as a store UI.");
            }

            Assert.That(protoMan.Index<EntityPrototype>("BaseSecurityUplinkRadioWardenHelper")
                .TryGetComponent<StoreComponent>(out var helperStore, compFact), Is.True);
            Assert.That(helperStore.CurrencyWhitelist, Is.EquivalentTo(new[] { FrontierUplinkCoin }),
                "Warden helper uplink must accept only Frontier Uplink Coins.");

            // Every security job that can use the uplink receives one in its starting gear.
            foreach (var (jobId, uplink, inBack) in SecurityJobs)
            {
                Assert.That(protoMan.TryIndex<JobPrototype>(jobId, out var job), Is.True, $"Job {jobId} must exist.");
                var gear = protoMan.Index<StartingGearPrototype>(job!.StartingGear!.Value);
                if (inBack)
                {
                    Assert.That(gear.Storage.TryGetValue("back", out var back), Is.True, $"{jobId} must fill the backpack.");
                    Assert.That(back, Does.Contain(new EntProtoId(uplink)), $"{jobId} must carry {uplink} in the backpack.");
                }
                else
                {
                    var found = new[] { "pocket1", "pocket2" }.Any(slot =>
                        gear.Equipment.TryGetValue(slot, out var item) && item == new EntProtoId(uplink));
                    Assert.That(found, Is.True, $"{jobId} must carry {uplink} in a pocket.");
                }
            }

            // Warden and Detective get a contraband appraisal tool.
            foreach (var jobId in new[] { "Warden", "Detective" })
            {
                var job = protoMan.Index<JobPrototype>(jobId);
                var gear = protoMan.Index<StartingGearPrototype>(job.StartingGear!.Value);
                Assert.That(gear.Storage.TryGetValue("back", out var back), Is.True);
                Assert.That(back, Does.Contain(new EntProtoId("ContrabandAppraisalTool")),
                    $"{jobId} must carry a contraband appraisal tool.");
            }

            // Contraband exchange hardware and appraisal tool use Frontier Uplink Coins.
            var console = protoMan.Index<EntityPrototype>("ComputerContrabandPalletConsole");
            Assert.That(console.TryGetComponent<ContrabandPalletConsoleComponent>(out var consoleComp, compFact), Is.True);
            Assert.That(consoleComp!.RewardType.Id, Is.EqualTo("FrontierUplinkCoin"));
            Assert.That(protoMan.Index<EntityPrototype>("ContrabandPallet")
                .TryGetComponent<ContrabandPalletComponent>(out _, compFact), Is.True);
            var tool = protoMan.Index<EntityPrototype>("ContrabandAppraisalTool");
            Assert.That(tool.TryGetComponent<ContrabandPriceGunComponent>(out var gun, compFact), Is.True);
            Assert.That(gun!.Currency, Is.EqualTo(FrontierUplinkCoin));

            // Syndicate and other redeemable contraband can be sold for Frontier Uplink Coins as well as doubloons.
            var hypo = protoMan.Index<EntityPrototype>("SyndiHypo");
            Assert.That(hypo.TryGetComponent<ContrabandComponent>(out var contraband, compFact), Is.True);
            Assert.That(contraband!.TurnInValues[FrontierUplinkCoin], Is.EqualTo(2),
                "Syndicate contraband must be redeemable for 2 Frontier Uplink Coins.");
            Assert.That(contraband.TurnInValues[new ProtoId<CurrencyPrototype>("Doubloon")], Is.EqualTo(2),
                "Pirate doubloon turn-in values must stay intact.");

            // Catalogue integrity: security listings cost Frontier Uplink Coins only, point at real products and
            // are whitelisted to security uplinks; every job gate uses a known security job.
            var securityJobIds = new HashSet<ProtoId<JobPrototype>>(SecurityJobs.Select(j => new ProtoId<JobPrototype>(j.Job)));
            var categories = new HashSet<ProtoId<StoreCategoryPrototype>>(SecurityCategories);
            var listings = protoMan.EnumeratePrototypes<ListingPrototype>()
                .Where(p => p.Categories.Overlaps(categories))
                .ToList();
            Assert.That(listings, Is.Not.Empty, "Security uplink catalogue must have listings.");
            Assert.That(listings.Count, Is.GreaterThanOrEqualTo(80), "Security uplink catalogue must be rich.");
            Assert.That(listings.Count(p => p.Categories.Contains("UplinkSecurityHardsuits")),
                Is.GreaterThanOrEqualTo(10), "Security uplink must offer many hardsuits.");
            Assert.That(listings.Count(p => p.Categories.Contains("UplinkSecurityWeapons")),
                Is.GreaterThanOrEqualTo(20), "Security uplink must offer plenty of weapons.");
            Assert.That(listings.Any(p => p.ProductEntity == PatrolHardsuit), Is.True);
            Assert.That(listings.Any(p => p.ProductEntity == ExperimentalHardsuit), Is.True);
            foreach (var product in new[]
                     {
                         "NFWeaponRifleAssaultVulcan", "NFWeaponPistolUniversalNfsd", "NFWeaponLauncherGrenadeNfsd",
                         "WeaponRevolverInspector", "WeaponLauncherChinaLake", "SecBreachingHammer",
                         "PlasteelArmingSword", "Truncheon", "TelescopicShield", "EnergyShield",
                     })
            {
                Assert.That(listings.Any(p => p.ProductEntity == product), Is.True,
                    $"Security uplink must include {product}.");
            }
            var medicalListings = listings.Where(p => p.Categories.Contains("UplinkSecurityMedical")).ToList();
            foreach (var product in new[]
                     {
                         "Brutepack", "Ointment", "Gauze", "Bloodpack", "SyringeAmbuzol",
                     })
            {
                Assert.That(medicalListings.Any(p => p.ProductEntity == product), Is.False,
                    $"Security uplink must not sell loose medical item {product}.");
            }
            foreach (var (listingId, product, cost) in new[]
                     {
                         ("UplinkSecurityMedkitFilled", "MedkitFilled", 1f),
                         ("UplinkSecurityMedkit", "MedkitCombatFilled", 2f),
                     })
            {
                var medkitListing = listings.Single(p => p.ID == listingId);
                Assert.Multiple(() =>
                {
                    Assert.That(medkitListing.Categories.Contains("UplinkSecurityMedical"), Is.True,
                        $"{listingId} must be in the security medical category.");
                    Assert.That(medkitListing.ProductEntity, Is.EqualTo(new EntProtoId(product)),
                        $"{listingId} must sell a single {product}, not a box.");
                    Assert.That(medkitListing.Cost[FrontierUplinkCoin].Float(), Is.EqualTo(cost),
                        $"{listingId} must cost {cost} FrontierUplinkCoin.");
                });
            }
            var combatMedkitJobs = listings.Single(p => p.ID == "UplinkSecurityMedkit").Conditions!
                .OfType<Content.Server.Store.Conditions.BuyerJobCondition>()
                .SelectMany(c => c.Whitelist!)
                .ToList();
            Assert.That(combatMedkitJobs, Is.EquivalentTo(new[]
                {
                    new ProtoId<JobPrototype>("HeadOfSecurity"),
                    new ProtoId<JobPrototype>("Warden"),
                    new ProtoId<JobPrototype>("Brigmedic"),
                }), "Combat medkit listing must keep its job restrictions.");
            foreach (var boxId in new[] { "MiniUplinkMedkitBoxBase", "MiniBoxMedkitFilled4", "MiniBoxMedkitCombatFilled4" })
            {
                Assert.That(protoMan.HasIndex<EntityPrototype>(boxId), Is.False,
                    $"{boxId} must be removed; medkits are sold one at a time.");
            }
            foreach (var product in new[] { "EmergencyMedipen", "CombatMedipen" })
            {
                Assert.That(medicalListings.Any(p => p.ProductEntity == product), Is.True,
                    $"Security uplink must still sell medipen {product} separately.");
            }
            foreach (var (box, _) in SecurityMagazineBoxes)
            {
                var listing = listings.SingleOrDefault(p => p.ProductEntity == box && p.Categories.Contains("UplinkSecurityAmmo"));
                Assert.That(listing, Is.Not.Null, $"Security uplink must sell magazine box {box}.");
                Assert.That(listing!.Cost[FrontierUplinkCoin].Float(), Is.EqualTo(1f),
                    $"Magazine box {box} must cost 1 FrontierUplinkCoin.");
            }
            foreach (var singleMag in new[]
                     {
                         "MagazinePistol", "MagazinePistolRubber", "MagazineRifle", "MagazineRifleRubber",
                         "MagazineShotgun", "MagazineShotgunBeanbag", "MagazineMagnum", "MagazineLightRifle",
                         "MagazinePistolSubMachineGun", "MagazinePistolSubMachineGunTopMounted",
                     })
            {
                Assert.That(listings.Any(p => p.ProductEntity == singleMag && p.Categories.Contains("UplinkSecurityAmmo")), Is.False,
                    $"Security uplink must not sell standalone magazine {singleMag}.");
            }
            var yellowWarden = listings.Single(p => p.ProductEntity == "ClothingOuterHardsuitSecWarden");
            var yellowWardenJobs = yellowWarden.Conditions!
                .OfType<Content.Server.Store.Conditions.BuyerJobCondition>()
                .SelectMany(c => c.Whitelist!)
                .ToList();
            Assert.Multiple(() =>
            {
                Assert.That(yellowWardenJobs, Does.Contain(new ProtoId<JobPrototype>("Warden")),
                    "Warden must be able to buy the yellow Warden hardsuit.");
                Assert.That(yellowWardenJobs, Does.Contain(new ProtoId<JobPrototype>("WardenHelper")),
                    "Warden helper must be able to buy the yellow Warden hardsuit.");
                Assert.That(listings.Any(p => p.ProductEntity == "CartridgeRocket" && p.Categories.Contains("UplinkSecurityAmmo")),
                    Is.True, "Security uplink must sell rockets for the RPG-7.");
                Assert.That(listings.Any(p => p.ProductEntity == "MagazinePistolHighCapacity"), Is.False,
                    "Security uplink must not sell a magazine that fits none of its pistols.");
            });
            foreach (var product in new[]
                     {
                         "WeaponLauncherChinaLake", "WeaponShotgunBulldog", "EnergySword", "EnergyShield",
                         "CombatMedipen", "WeaponLaserGun", "WeaponLauncherRocket", "GrenadeEMP",
                         "CartridgeRocket", "WeaponEnergyShotgun", "ClothingShoesBootsMagAdv",
                     })
            {
                Assert.That(protoMan.Index<EntityPrototype>(product)
                    .TryGetComponent<ContrabandComponent>(out var gearContraband, compFact), Is.True,
                    $"{product} must be contraband restricted to security.");
                Assert.That(gearContraband!.AllowedDepartments,
                    Does.Contain(new ProtoId<DepartmentPrototype>("Security")),
                    $"{product} must be allowed for security.");
            }
            Assert.That(listings.Any(p => p.ProductEntity == "EnergyMagRifleLethal"
                    && p.Categories.Contains("UplinkSecurityAmmo")), Is.True,
                "Security uplink must sell magazines for the energy rifle.");
            foreach (var listing in listings)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(listing.Cost, Is.Not.Empty, $"Listing {listing.ID} must have a cost.");
                    Assert.That(listing.Cost.Keys.All(k => k == FrontierUplinkCoin), Is.True,
                        $"Listing {listing.ID} must cost Frontier Uplink Coins only.");
                    Assert.That(listing.ProductEntity, Is.Not.Null, $"Listing {listing.ID} has no productEntity.");
                    Assert.That(protoMan.HasIndex<EntityPrototype>(listing.ProductEntity!.Value), Is.True,
                        $"Listing {listing.ID} points to a missing product prototype.");
                    Assert.That(listing.Conditions, Is.Not.Null.And.Not.Empty,
                        $"Listing {listing.ID} must be restricted to security uplinks.");
                });
                var jobConditions = listing.Conditions!.OfType<Content.Server.Store.Conditions.BuyerJobCondition>().ToList();
                foreach (var condition in jobConditions)
                {
                    Assert.That(condition.Whitelist, Is.Not.Null.And.Not.Empty,
                        $"Listing {listing.ID} has an empty job whitelist.");
                    Assert.That(condition.Whitelist!.All(securityJobIds.Contains), Is.True,
                        $"Listing {listing.ID} whitelists a non-security job.");
                }
            }

            foreach (var (listingId, product, fucCost) in new[]
                     {
                         ("UplinkSecurityLaserSwordBlue", "LightsaberBlue", 6f),
                         ("UplinkSecurityLaserSwordGreen", "LightsaberGreen", 6f),
                         ("UplinkSecurityLaserSwordPurple", "LightsaberPurple", 6f),
                     })
            {
                var swordListing = listings.Single(l => l.ID == listingId);
                Assert.Multiple(() =>
                {
                    Assert.That(swordListing.ProductEntity, Is.EqualTo(new EntProtoId(product)));
                    Assert.That(swordListing.Cost.Keys, Is.EquivalentTo(new[] { FrontierUplinkCoin }),
                        $"{listingId} must cost Frontier Uplink Coins only.");
                    Assert.That(swordListing.Cost[FrontierUplinkCoin].Float(), Is.EqualTo(fucCost));
                    var jobs = swordListing.Conditions!
                        .OfType<Content.Server.Store.Conditions.BuyerJobCondition>()
                        .SelectMany(c => c.Whitelist!)
                        .ToList();
                    Assert.That(jobs, Is.EquivalentTo(new[] { new ProtoId<JobPrototype>("WardenHelper") }),
                        $"{listingId} must be available to the warden helper.");
                });
            }
        });

        var map = await pair.CreateTestMap();
        var spawnedBoxes = new List<(string Item, EntityUid Uid)>();
        await server.WaitPost(() =>
        {
            foreach (var (box, item) in SecurityMagazineBoxes)
                spawnedBoxes.Add((item, entMan.SpawnEntity(box, map.GridCoords)));
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            foreach (var (item, uid) in spawnedBoxes)
            {
                var storage = entMan.GetComponent<StorageComponent>(uid);
                var contents = storage.Container.ContainedEntities;
                Assert.That(contents, Has.Count.EqualTo(4), $"Box containing {item} must hold all 4 items inside storage.");
                Assert.That(contents.All(e => entMan.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == item), Is.True,
                    $"Box must contain only {item}.");
            }
        });

        await pair.CleanReturnAsync();
    }

    private static readonly (string Box, string Item)[] SecurityMagazineBoxes =
    {
        ("BoxMagazinePistol", "MagazinePistol"),
        ("MiniBoxMagazinePistolRubber", "MagazinePistolRubber"),
        ("BoxMagazineRifle", "MagazineRifle"),
        ("MiniBoxMagazineRifleRubber", "MagazineRifleRubber"),
        ("BoxMagazineShotgun", "MagazineShotgun"),
        ("BoxMagazineShotgunBeanbag", "MagazineShotgunBeanbag"),
        ("MiniBoxMagazineMagnum", "MagazineMagnum"),
        ("BoxMagazineLightRifle", "MagazineLightRifle"),
        ("MiniBoxMagazinePistolSubMachineGun", "MagazinePistolSubMachineGun"),
        ("MiniBoxMagazinePistolSubMachineGunTopMounted", "MagazinePistolSubMachineGunTopMounted"),
    };

    [Test]
    public async Task SecurityBeltAcceptsExpandedGear()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var storage = server.System<SharedStorageSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Both the duty belt and the security carrier inherit the unrestricted 8x2 belt storage.
            foreach (var beltId in new[] { "ClothingBeltSecurity", "ClothingBeltSecurityWebbing" })
            {
                var belt = entMan.SpawnEntity(beltId, map.GridCoords);
                foreach (var itemId in new[]
                         {
                             "MagazineRifle", "MedkitCombatFilled", "Handcuffs", "Flash", "WeaponPistolMk58",
                         })
                {
                    var item = entMan.SpawnEntity(itemId, map.GridCoords);
                    var inserted = storage.Insert(belt, item, out _, out var reason, playSound: false);
                    Assert.That(inserted, Is.True, $"{beltId} must accept {itemId}: {reason}");
                }
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SecurityUplinkTradeInAndPurchaseWork()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var compFact = server.ResolveDependency<IComponentFactory>();
        var mapSystem = server.System<SharedMapSystem>();
        var uiSystem = server.System<SharedUserInterfaceSystem>();
        var useDelay = server.System<UseDelaySystem>();
        var storeSystem = server.System<StoreSystem>();
        var mindSystem = server.System<SharedMindSystem>();
        var tileDef = server.ResolveDependency<ITileDefinitionManager>()[ "Plating" ];
        var map = await pair.CreateTestMap();

        EntityUid gridUid = default;
        EntityUid console = default;
        EntityUid pallet = default;
        EntityUid tool = default;
        EntityUid mob = default;
        EntityUid contraband = default;
        EntityUid steel = default;
        EntityUid buyer = default;
        EntityUid uplink = default;

        await server.WaitPost(() =>
        {
            gridUid = map.Grid.Owner;
            for (var x = 0; x <= 8; x++)
                mapSystem.SetTile(gridUid, map.Grid.Comp, new Vector2i(x, 0), new Tile(tileDef.TileId));

            console = entMan.SpawnEntity("ComputerContrabandPalletConsole", new EntityCoordinates(gridUid, 1.5f, 0.5f));
            pallet = entMan.SpawnEntity("ContrabandPallet", new EntityCoordinates(gridUid, 2.5f, 0.5f));
            tool = entMan.SpawnEntity("ContrabandAppraisalTool", new EntityCoordinates(gridUid, 0.5f, 0.5f));
            mob = entMan.SpawnEntity("MobHuman", new EntityCoordinates(gridUid, 4.5f, 0.5f));
            buyer = entMan.SpawnEntity("HumanUniformDummy", new EntityCoordinates(gridUid, 6.5f, 0.5f));
            uplink = entMan.SpawnEntity("BaseSecurityUplinkRadioOfficer", new EntityCoordinates(gridUid, 7.5f, 0.5f));

            // SyndiHypo inherits BaseSyndicateContraband, redeemable for 2 Frontier Uplink Coins.
            contraband = entMan.SpawnEntity("SyndiHypo", new EntityCoordinates(gridUid, 2.2f, 0.5f));
            // A non-contraband item on the pallet must be ignored.
            steel = entMan.SpawnEntity("SheetSteel1", new EntityCoordinates(gridUid, 2.8f, 0.5f));
        });

        await server.WaitAssertion(() =>
        {
            var contrabandComp = entMan.GetComponent<ContrabandComponent>(contraband);
            Assert.That(contrabandComp.TurnInValues[FrontierUplinkCoin], Is.EqualTo(2),
                "Syndicate contraband must be worth 2 Frontier Uplink Coins.");

            var gun = entMan.GetComponent<ContrabandPriceGunComponent>(tool);
            Assert.That(gun.Currency, Is.EqualTo(FrontierUplinkCoin));
            Assert.That(gun.LocStringPrefix, Is.EqualTo(string.Empty));

            // Appraise: only the contraband item counts, valued at 2 FUC.
            entMan.EventBus.RaiseLocalEvent(console,
                new BoundUIOpenedEvent(ContrabandPalletConsoleUiKey.Contraband, console, mob));
            Assert.That(uiSystem.TryGetUiState<ContrabandPalletConsoleInterfaceState>(console,
                ContrabandPalletConsoleUiKey.Contraband, out var state), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(state!.Enabled, Is.True);
                Assert.That(state.Count, Is.EqualTo(1), "Only contraband on the pallet must be counted");
                Assert.That(state.Appraisal, Is.EqualTo(2), "The appraisal must use Frontier Uplink Coin turn-in values");
            });

            // The appraisal tool scans a contraband item for Frontier Uplink Coins and goes on cooldown.
            var useDelayComp = entMan.GetComponent<UseDelayComponent>(tool);
            var interact = new AfterInteractEvent(mob, tool, contraband,
                new EntityCoordinates(gridUid, 2.5f, 0.5f), true);
            entMan.EventBus.RaiseLocalEvent(tool, interact);
            Assert.That(interact.Handled, Is.True, "Scanning contraband must be handled by the appraisal tool");
            Assert.That(useDelay.IsDelayed((tool, useDelayComp)), Is.True, "Scanning must start the use delay");
        });

        EntityUid soldItem = default;
        EntityUid keptItem = default;
        await server.WaitPost(() =>
        {
            soldItem = contraband;
            keptItem = steel;
            entMan.EventBus.RaiseLocalEvent(console, new ContrabandPalletSellMessage { Actor = mob });
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.EntityExists(soldItem), Is.False, "Sold contraband must be consumed");
            Assert.That(entMan.EntityExists(keptItem), Is.True, "Non-contraband on the pallet must not be sold");
            Assert.That(CountCoins(entMan, gridUid), Is.EqualTo(2),
                "Selling 2 FUC worth of contraband must pay 2 Frontier Uplink Coins");

            Assert.That(uiSystem.TryGetUiState<ContrabandPalletConsoleInterfaceState>(console,
                ContrabandPalletConsoleUiKey.Contraband, out var state), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(state!.Enabled, Is.True);
                Assert.That(state.Count, Is.EqualTo(0), "The pallet must be empty after the sale");
                Assert.That(state.Appraisal, Is.EqualTo(0));
            });
        });

        // Store: a jobless buyer can buy unrestricted goods but cannot see job-gated hardsuits.
        var coinsBefore = 0f;
        var patrolCost = 0f;
        await server.WaitPost(() =>
        {
            var mind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mind, buyer, mind: mind);
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(uplink);
            var available = storeSystem.GetAvailableListings(buyer, uplink, store).ToList();
            Assert.That(available.Any(x => x.ID == "UplinkSecurityHardsuitPatrol"), Is.True,
                "Jobless buyer must see unrestricted security hardsuits.");
            Assert.That(available.Any(x => x.ID == "UplinkSecurityHardsuitExperimental"), Is.False,
                "HoS-only listing must be hidden from a jobless buyer.");
            Assert.That(available.All(x => x.Cost.Keys.All(k => k.Id == FrontierUplinkCoin.Id)), Is.True,
                "All available security listings must be priced in Frontier Uplink Coins.");
            coinsBefore = store.Balance[FrontierUplinkCoin].Float();
            patrolCost = store.FullListingsCatalog.First(x => x.ID == "UplinkSecurityHardsuitPatrol").Cost[FrontierUplinkCoin].Float();
        });

        await server.WaitPost(() =>
        {
            server.EntMan.EventBus.RaiseLocalEvent(uplink,
                new StoreBuyListingMessage("UplinkSecurityHardsuitPatrol") { Actor = buyer });
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(uplink);
            Assert.That(store.Balance[FrontierUplinkCoin].Float(), Is.EqualTo(coinsBefore - patrolCost),
                "Buying a patrol hardsuit must debit its Frontier Uplink Coin cost.");
            var count = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == PatrolHardsuit)
                    count++;
            }
            Assert.That(count, Is.EqualTo(1), "Buying a patrol hardsuit must spawn the product.");
        });

        // Inserting a coin stack tops up the store balance and consumes the stack.
        EntityUid stack = default;
        var balanceBefore = 0f;
        await server.WaitPost(() =>
        {
            stack = entMan.SpawnEntity("FrontierUplinkCoin5", new EntityCoordinates(gridUid, 6.5f, 0.5f));
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var currency = entMan.GetComponent<CurrencyComponent>(stack);
            balanceBefore = entMan.GetComponent<StoreComponent>(uplink).Balance[FrontierUplinkCoin].Float();
            Assert.That(currency.Price[FrontierUplinkCoin].Float(), Is.EqualTo(1f),
                "One Frontier Uplink Coin must be worth 1 FUC.");
            Assert.That(storeSystem.TryAddCurrency(
                new Entity<CurrencyComponent?>(stack, currency),
                new Entity<StoreComponent?>(uplink, entMan.GetComponent<StoreComponent>(uplink))), Is.True,
                "Security uplink must accept a Frontier Uplink Coin stack.");
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(uplink);
            Assert.That(store.Balance[FrontierUplinkCoin].Float(), Is.EqualTo(balanceBefore + 5f),
                "Inserting FrontierUplinkCoin5 must add 5 FUC.");
            Assert.That(entMan.Deleted(stack) || entMan.IsQueuedForDeletion(stack), Is.True,
                "Inserted coin stack must be consumed.");
        });

        EntityUid helperUplink = default;
        EntityUid helperBuyer = default;
        await server.WaitPost(() =>
        {
            helperUplink = entMan.SpawnEntity("BaseSecurityUplinkRadioWardenHelper", new EntityCoordinates(gridUid, 8.5f, 0.5f));
            helperBuyer = entMan.SpawnEntity("HumanUniformDummy", new EntityCoordinates(gridUid, 9.5f, 0.5f));
            var mind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mind, helperBuyer, mind: mind);
            if (mindSystem.TryGetMind(helperBuyer, out var mindId, out _))
                server.System<Content.Server.Roles.RoleSystem>().MindAddJobRole(mindId, jobPrototype: "WardenHelper");
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(helperUplink);
            Assert.That(store.Balance[FrontierUplinkCoin].Float(), Is.EqualTo(20f),
                "Warden helper uplink must start with 20 Frontier Uplink Coins.");
            var available = storeSystem.GetAvailableListings(helperBuyer, helperUplink, store).ToList();
            Assert.That(available.Any(l => l.ID == "UplinkSecurityLaserSwordBlue"), Is.True,
                "Warden helper must see laser swords in the uplink.");
            Assert.That(storeSystem.GetAvailableListings(buyer, helperUplink, store)
                .Any(l => l.ID == "UplinkSecurityLaserSwordBlue"), Is.False,
                "Jobless buyer must not see WardenHelper-gated laser swords.");
        });
        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(helperUplink,
                new StoreBuyListingMessage("UplinkSecurityLaserSwordBlue") { Actor = helperBuyer });
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(helperUplink);
            Assert.That(store.Balance[FrontierUplinkCoin].Float(), Is.EqualTo(14f),
                "Buying a 6 FUC laser sword from 20 FUC must leave 14 FUC.");
            var swords = 0;
            var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
            while (query.MoveNext(out _, out var meta))
            {
                if (meta.EntityPrototype?.ID == "LightsaberBlue")
                    swords++;
            }
            Assert.That(swords, Is.EqualTo(1), "Buying the laser sword must spawn LightsaberBlue.");
        });

        await pair.CleanReturnAsync();
    }
}
