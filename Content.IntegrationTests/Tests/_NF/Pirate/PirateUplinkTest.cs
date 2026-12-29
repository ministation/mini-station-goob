// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Pair;
using Content.Server.Store.Components;
using Content.Server.Store.Systems;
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
            foreach (var product in new[] { "Brutepack", "Ointment", "Gauze", "Bloodpack", "MedkitFilled", "MedkitCombatFilled" })
            {
                Assert.That(pirateListings.Any(p => p.ProductEntity == product && p.Categories.Contains("UplinkPirateMedical")),
                    Is.False, $"Pirate uplink must not sell loose medical item or single medkit {product}.");
            }
            foreach (var id in new[] { "UplinkPirateMedkitFilled", "UplinkPirateMedkitCombatFilled", "UplinkPirateMagazineBoxHighCaliberExplosive" })
            {
                var listing = pirateListings.Single(p => p.ID == id);
                Assert.That(listing.Cost[Doubloon].Float(), Is.EqualTo(1f), $"{id} must cost 1 Doubloon.");
            }
            Assert.That(protoMan.Index<EntityPrototype>("NFWeaponCarbineBreeze")
                .TryGetComponent<BallisticAmmoProviderComponent>(out var breezeAmmo, server.ResolveDependency<IComponentFactory>()), Is.True);
            Assert.That(breezeAmmo!.Capacity, Is.EqualTo(15), "Breeze must hold 15 explosive .50 rounds.");
            var compFact = server.ResolveDependency<IComponentFactory>();
            Assert.That(protoMan.Index<EntityPrototype>("MagazineHighCaliberExplosive")
                .TryGetComponent<BallisticAmmoProviderComponent>(out var expMagAmmo, compFact), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(expMagAmmo!.MayTransfer, Is.True,
                    "Explosive .50 magazine must transfer rounds into Breeze.");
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
            ("MiniBoxMedkitFilled4", "MedkitFilled"),
            ("MiniBoxMedkitCombatFilled4", "MedkitCombatFilled"),
            ("MiniBoxMagazineHighCaliberExplosive", "MagazineHighCaliberExplosive"),
        };
        var spawnedBoxes = new List<(string Item, EntityUid Uid)>();
        await server.WaitPost(() =>
        {
            foreach (var (box, item) in expectedBoxes)
                spawnedBoxes.Add((item, entMan.SpawnEntity(box, coords)));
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
