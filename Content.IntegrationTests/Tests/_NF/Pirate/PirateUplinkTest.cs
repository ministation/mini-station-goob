// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server.Store.Components;
using Content.Server.Store.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Mind;
using Content.Shared.Storage;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.Tag;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF.Pirate;

/// <summary>
/// Checks the pirate uplink: doubloon currency, listing catalogue integrity,
/// job gating, purchase and currency top-up.
/// </summary>
[TestFixture]
public sealed class PirateUplinkTest
{
    private static readonly ProtoId<CurrencyPrototype> Doubloon = "Doubloon";
    private const string RevolverProduct = "NFWeaponRevolverPirate";

    private static readonly ProtoId<StoreCategoryPrototype>[] PirateCategories =
    {
        "UplinkPirateHardsuits",
        "UplinkPirateWeapons",
        "UplinkPirateAmmo",
        "UplinkPirateUtility",
        "UplinkPirateExplosives",
        "UplinkPirateMedical",
    };

    [Test]
    public async Task PirateUplinkUsesDoubloonsAndListsPirateGoods()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var testMap = await pair.CreateTestMap();
        await server.WaitIdleAsync();

        var entMan = server.ResolveDependency<IEntityManager>();
        var protoMan = server.ResolveDependency<IPrototypeManager>();
        var storeSystem = server.System<StoreSystem>();
        var mindSystem = server.System<SharedMindSystem>();

        var coords = testMap.GridCoords;
        EntityUid buyer = default;
        EntityUid captainUplink = default;
        EntityUid crewUplink = default;
        EntityUid emptyUplink = default;
        EntityUid debugUplink = default;

        await server.WaitPost(() =>
        {
            buyer = entMan.SpawnEntity("HumanUniformDummy", coords);
            var mind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mind, buyer, mind: mind);

            captainUplink = entMan.SpawnEntity("BasePirateUplinkRadioPirateCaptain", coords);
            crewUplink = entMan.SpawnEntity("BasePirateUplinkPirateCrew", coords);
            emptyUplink = entMan.SpawnEntity("BasePirateUplink", coords);
            debugUplink = entMan.SpawnEntity("BasePirateUplinkRadioDebug", coords);
        });
        await server.WaitIdleAsync();

        await server.WaitAssertion(() =>
        {
            var captainStore = entMan.GetComponent<StoreComponent>(captainUplink);
            var crewStore = entMan.GetComponent<StoreComponent>(crewUplink);
            var emptyStore = entMan.GetComponent<StoreComponent>(emptyUplink);
            var debugStore = entMan.GetComponent<StoreComponent>(debugUplink);

            Assert.Multiple(() =>
            {
                Assert.That(captainStore.CurrencyWhitelist, Does.Contain(Doubloon),
                    "Pirate uplink must accept Doubloons.");
                Assert.That(captainStore.Balance[Doubloon].Float(), Is.EqualTo(30f),
                    "Pirate captain uplink must start with 30 DB.");
                Assert.That(crewStore.Balance[Doubloon].Float(), Is.EqualTo(25f),
                    "Pirate crew uplink must start with 25 DB.");
                Assert.That(emptyStore.Balance[Doubloon].Float(), Is.EqualTo(0f),
                    "Empty pirate uplink must start with 0 DB.");
                Assert.That(debugStore.Balance[Doubloon].Float(), Is.EqualTo(99999f),
                    "Debug pirate uplink must start with 99999 DB.");
                Assert.That(server.System<TagSystem>().HasTag(captainUplink, "PirateUplink"), Is.True,
                    "Pirate uplink must carry the PirateUplink tag for store whitelists.");
                Assert.That(entMan.HasComponent<ActivatableUIComponent>(captainUplink), Is.True,
                    "Pirate uplink must be openable as a store UI.");
            });

            // Catalogue integrity: everything in the pirate categories costs Doubloons only.
            var categories = new HashSet<ProtoId<StoreCategoryPrototype>>(PirateCategories);
            var pirateListings = protoMan.EnumeratePrototypes<ListingPrototype>()
                .Where(p => p.Categories.Overlaps(categories))
                .ToList();
            Assert.That(pirateListings, Is.Not.Empty, "Pirate uplink catalogue must have listings.");
            Assert.That(pirateListings.Any(p => p.ID == "UplinkPirateRevolver"), Is.True,
                "Catalogue must contain the pirate revolver listing.");
            Assert.That(pirateListings.Any(p => p.Categories.Contains("UplinkPirateMedical")), Is.True,
                "Catalogue must contain pirate medical listings.");
            foreach (var id in new[]
                     {
                         "UplinkPirateShotgun",
                         "UplinkPirateEmergencyMedipen", "UplinkPirateMedkitFilled", "UplinkPirateCombatMedipen",
                         "UplinkPirateMedkitCombatFilled", "UplinkPirateMagazineBoxHighCaliberExplosive",
                     })
            {
                Assert.That(pirateListings.Any(p => p.ID == id), Is.True,
                    $"Catalogue must contain {id}.");
            }
            Assert.That(pirateListings.Any(p => p.ID == "UplinkPirateRifle" || p.ProductEntity == "WeaponRifleLecter"),
                Is.False, "Pirate uplink must not sell the Lecter.");
            foreach (var product in new[] { "Brutepack", "Ointment", "Gauze", "Bloodpack" })
            {
                Assert.That(pirateListings.Any(p => p.ProductEntity == product && p.Categories.Contains("UplinkPirateMedical")),
                    Is.False, $"Pirate uplink must not sell loose medical item {product}.");
            }
            foreach (var (id, product, cost) in new[]
                     {
                         ("UplinkPirateMedkitFilled", "MedkitFilled", 1f),
                         ("UplinkPirateMedkitCombatFilled", "MedkitCombatFilled", 2f),
                     })
            {
                var listing = pirateListings.Single(p => p.ID == id);
                Assert.Multiple(() =>
                {
                    Assert.That(listing.Categories.Contains("UplinkPirateMedical"), Is.True,
                        $"{id} must be in the pirate medical category.");
                    Assert.That(listing.ProductEntity, Is.EqualTo(new EntProtoId(product)),
                        $"{id} must sell a single {product}, not a box.");
                    Assert.That(listing.Cost[Doubloon].Float(), Is.EqualTo(cost),
                        $"{id} must cost {cost} Doubloon.");
                });
            }
            var magazineBox = pirateListings.Single(p => p.ID == "UplinkPirateMagazineBoxHighCaliberExplosive");
            Assert.That(magazineBox.Cost[Doubloon].Float(), Is.EqualTo(1f),
                "UplinkPirateMagazineBoxHighCaliberExplosive must cost 1 Doubloon.");
            var hoverbike = pirateListings.Single(p => p.ID == "UplinkPirateHoverbike");
            Assert.Multiple(() =>
            {
                Assert.That(hoverbike.ProductEntity, Is.EqualTo(new EntProtoId("VehicleHoverbikePirateKey")),
                    "UplinkPirateHoverbike must sell the pirate hoverbike key.");
                Assert.That(hoverbike.Cost[Doubloon].Float(), Is.EqualTo(5f),
                    "UplinkPirateHoverbike must cost 5 Doubloon.");
                Assert.That(hoverbike.Conditions!.OfType<Content.Server.Store.Conditions.BuyerJobCondition>(),
                    Is.Empty, "Hoverbike must be available to every pirate, not only the captain.");
            });
            foreach (var boxId in new[] { "MiniUplinkMedkitBoxBase", "MiniBoxMedkitFilled4", "MiniBoxMedkitCombatFilled4" })
            {
                Assert.That(protoMan.HasIndex<EntityPrototype>(boxId), Is.False,
                    $"{boxId} must be removed; medkits are sold one at a time.");
            }
            var compFact = server.ResolveDependency<IComponentFactory>();
            var breezeProto = protoMan.Index<EntityPrototype>("NFWeaponCarbineBreeze");
            Assert.That(breezeProto.TryGetComponent<ChamberMagazineAmmoProviderComponent>(out _, compFact), Is.True,
                "Breeze must feed from a magazine and a chamber.");
            Assert.That(breezeProto.TryGetComponent<BallisticAmmoProviderComponent>(out _, compFact), Is.False,
                "Breeze must no longer use built-in ballistic ammo storage.");
            Assert.That(breezeProto.TryGetComponent<ItemSlotsComponent>(out var breezeSlots, compFact), Is.True,
                "Breeze must have item slots for its magazine and chamber.");
            var breezeMagSlot = breezeSlots!.Slots["gun_magazine"];
            var breezeChamberSlot = breezeSlots.Slots["gun_chamber"];
            Assert.Multiple(() =>
            {
                Assert.That(breezeMagSlot.StartingItem?.Id, Is.EqualTo("MagazineHighCaliberExplosive"),
                    "Breeze must start with an explosive .50 magazine.");
                Assert.That(breezeMagSlot.Whitelist?.Tags?.Any(t => t.Id == "MagazineHighCaliber") ?? false, Is.True,
                    "Breeze magazine slot must whitelist MagazineHighCaliber.");
                Assert.That(breezeChamberSlot.StartingItem?.Id, Is.EqualTo("CartridgeHighCaliberExplosive"),
                    "Breeze must start with an explosive .50 round in the chamber.");
                Assert.That(breezeChamberSlot.Whitelist?.Tags?.Any(t => t.Id == "CartridgeHighCaliber") ?? false, Is.True,
                    "Breeze chamber slot must whitelist CartridgeHighCaliber.");
            });
            foreach (var magId in new[] { "MagazineHighCaliber", "MagazineHighCaliberExplosive" })
            {
                Assert.That(protoMan.Index<EntityPrototype>(magId)
                    .TryGetComponent<TagComponent>(out var magTags, compFact), Is.True,
                    $"{magId} must have a Tag component.");
                Assert.That(magTags!.Tags.Any(t => t.Id == "MagazineHighCaliber"), Is.True,
                    $"{magId} must carry the MagazineHighCaliber tag to fit Breeze.");
            }
            Assert.That(protoMan.Index<EntityPrototype>("MagazineHighCaliberExplosive")
                .TryGetComponent<BallisticAmmoProviderComponent>(out var expMagAmmo, compFact), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(expMagAmmo!.MayTransfer, Is.True,
                    "Explosive .50 magazine must be transferable.");
                Assert.That(expMagAmmo.Proto?.Id, Is.EqualTo("CartridgeHighCaliberExplosive"),
                    "Box magazine must be loaded with explosive .50 rounds.");
                Assert.That(expMagAmmo.Capacity, Is.EqualTo(15), "Each magazine must hold 15 rounds.");
            });
            Assert.That(protoMan.Index<EntityPrototype>("CartridgeHighCaliberExplosive")
                .TryGetComponent<TagComponent>(out var cartTags, compFact), Is.True);
            Assert.That(cartTags!.Tags.Any(t => t.Id == "CartridgeHighCaliber"), Is.True,
                "Explosive .50 cartridge must match Breeze's CartridgeHighCaliber whitelist.");
            foreach (var id in new[] { "UplinkPirateShotgunAmmo", "UplinkPirateShotgunAmmoBeanbag" })
            {
                var ammo = pirateListings.Single(p => p.ID == id);
                Assert.That(ammo.Cost[Doubloon].Float(), Is.EqualTo(1f),
                    $"{id} must cost 1 Doubloon.");
            }
            foreach (var listing in pirateListings)
            {
                Assert.Multiple(() =>
                {
                    Assert.That(listing.Cost.Keys, Is.EquivalentTo(new[] { Doubloon }),
                        $"Listing {listing.ID} must cost Doubloons only.");
                    Assert.That(listing.ProductEntity, Is.Not.Null, $"Listing {listing.ID} has no productEntity.");
                    Assert.That(protoMan.HasIndex<EntityPrototype>(listing.ProductEntity!.Value), Is.True,
                        $"Listing {listing.ID} points to a missing product prototype.");
                    Assert.That(listing.Icon, Is.Not.Null, $"Listing {listing.ID} has no icon.");
                    Assert.That(listing.Conditions, Is.Not.Null.And.Not.Empty,
                        $"Listing {listing.ID} must be restricted to pirate uplinks.");
                });
            }

            // Available listings for a jobless buyer: unrestricted pirate goods only.
            var available = storeSystem.GetAvailableListings(buyer, captainUplink, captainStore).ToList();
            Assert.That(available.Any(x => x.ID == "UplinkPirateRevolver"), Is.True,
                "Jobless buyer must see unrestricted pirate weapons.");
            Assert.That(available.Any(x => x.ID == "UplinkPirateHardsuitCaptain"), Is.False,
                "Captain-only listing must be hidden from a jobless buyer.");
            Assert.That(available.Any(x => x.ID == "UplinkEnergyCutlass"), Is.False,
                "Captain-only listing must be hidden from a jobless buyer.");
            Assert.That(available.Any(x => x.ID == "UplinkPirateHoverbike"), Is.True,
                "Hoverbike must be available to a jobless pirate buyer.");
            Assert.That(available.All(x => x.Cost.Keys.All(k => k.Id == Doubloon.Id)), Is.True,
                "All available pirate listings must be priced in Doubloons.");
        });

        var balanceBefore = 0f;
        var revolverCost = 0f;
        var revolversBefore = 0;
        await server.WaitAssertion(() =>
        {
            var captainStore = entMan.GetComponent<StoreComponent>(captainUplink);
            var listing = captainStore.FullListingsCatalog.First(x => x.ID == "UplinkPirateRevolver");
            balanceBefore = captainStore.Balance[Doubloon].Float();
            revolverCost = listing.Cost[Doubloon].Float();
            revolversBefore = CountEntities(entMan, RevolverProduct);
        });

        // A job-gated listing cannot be bought by a buyer without the pirate captain job.
        await server.WaitPost(() =>
        {
            server.EntMan.EventBus.RaiseLocalEvent(captainUplink,
                new StoreBuyListingMessage("UplinkPirateHardsuitCaptain") { Actor = buyer });
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var captainStore = entMan.GetComponent<StoreComponent>(captainUplink);
            Assert.That(captainStore.Balance[Doubloon].Float(), Is.EqualTo(balanceBefore),
                "A job-gated listing must not be purchased by an unqualified buyer.");
        });

        // Buy a revolver for Doubloons: balance is debited and the product is spawned.
        await server.WaitPost(() =>
        {
            server.EntMan.EventBus.RaiseLocalEvent(captainUplink,
                new StoreBuyListingMessage("UplinkPirateRevolver") { Actor = buyer });
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var captainStore = entMan.GetComponent<StoreComponent>(captainUplink);
            Assert.That(captainStore.Balance[Doubloon].Float(), Is.EqualTo(balanceBefore - revolverCost),
                "Buying a revolver must debit its Doubloon cost.");
            Assert.That(CountEntities(entMan, RevolverProduct), Is.EqualTo(revolversBefore + 1),
                "Buying a revolver must spawn the product entity.");
        });

        // Inserting a doubloon stack tops up the store balance and consumes the stack.
        var doubloonStack = 0f;
        EntityUid stack = default;
        await server.WaitPost(() =>
        {
            stack = entMan.SpawnEntity("Doubloon5", coords);
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var currency = entMan.GetComponent<CurrencyComponent>(stack);
            var before = entMan.GetComponent<StoreComponent>(captainUplink).Balance[Doubloon].Float();
            doubloonStack = before;
            Assert.That(currency.Price[Doubloon].Float(), Is.EqualTo(1f), "One doubloon must be worth 1 DB.");
            var store = entMan.GetComponent<StoreComponent>(captainUplink);
            Assert.That(storeSystem.TryAddCurrency(new Entity<CurrencyComponent?>(stack, currency), new Entity<StoreComponent?>(captainUplink, store)), Is.True,
                "Pirate uplink must accept a doubloon stack.");
        });
        await server.WaitIdleAsync();
        await server.WaitAssertion(() =>
        {
            var store = entMan.GetComponent<StoreComponent>(captainUplink);
            Assert.That(store.Balance[Doubloon].Float(), Is.EqualTo(doubloonStack + 5f),
                "Inserting Doubloon5 must add 5 DB to the pirate uplink.");
            Assert.That(entMan.Deleted(stack) || entMan.IsQueuedForDeletion(stack), Is.True,
                "Inserted doubloon stack must be consumed.");
        });

        var expectedBoxes = new (string Box, string Item)[]
        {
            ("MiniBoxMagazineHighCaliberExplosive", "MagazineHighCaliberExplosive"),
        };
        var spawnedBoxes = new List<(string Item, EntityUid Uid)>();
        EntityUid breeze = default;
        EntityUid standardMag = default;
        EntityUid antiMaterielMag = default;
        await server.WaitPost(() =>
        {
            foreach (var (box, item) in expectedBoxes)
                spawnedBoxes.Add((item, entMan.SpawnEntity(box, coords)));
            breeze = entMan.SpawnEntity("NFWeaponCarbineBreeze", coords);
            standardMag = entMan.SpawnEntity("MagazineHighCaliber", coords);
            antiMaterielMag = entMan.SpawnEntity("MagazineAntiMateriel", coords);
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

            var itemSlots = server.System<ItemSlotsSystem>();
            var spawnSlots = entMan.GetComponent<ItemSlotsComponent>(breeze);
            var spawnMagSlot = spawnSlots.Slots["gun_magazine"];
            var spawnChamberSlot = spawnSlots.Slots["gun_chamber"];
            Assert.Multiple(() =>
            {
                Assert.That(spawnMagSlot.Item, Is.Not.Null, "Spawned Breeze must come with a loaded magazine.");
                Assert.That(entMan.GetComponent<MetaDataComponent>(spawnMagSlot.Item!.Value).EntityPrototype?.ID,
                    Is.EqualTo("MagazineHighCaliberExplosive"),
                    "Spawned Breeze must start with an explosive .50 magazine.");
                Assert.That(spawnChamberSlot.Item, Is.Not.Null, "Spawned Breeze must come with a chambered round.");
                Assert.That(entMan.GetComponent<MetaDataComponent>(spawnChamberSlot.Item!.Value).EntityPrototype?.ID,
                    Is.EqualTo("CartridgeHighCaliberExplosive"),
                    "Spawned Breeze must start with an explosive .50 round in the chamber.");
                Assert.That(itemSlots.CanInsert(breeze, standardMag, null, spawnMagSlot, swap: true), Is.True,
                    "Breeze must accept a standard MagazineHighCaliber.");
                Assert.That(itemSlots.CanInsert(breeze, antiMaterielMag, null, spawnMagSlot, swap: true), Is.False,
                    "Breeze must reject a .60 Anti-Materiel magazine.");
            });
        });

        await pair.CleanReturnAsync();
    }

    private static int CountEntities(IEntityManager entMan, string prototypeId)
    {
        var count = 0;
        var query = entMan.EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out _, out var meta))
        {
            if (meta.EntityPrototype?.ID == prototypeId)
                count++;
        }
        return count;
    }
}
