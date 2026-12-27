// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server._NF.Market.Components;
using Content.Server._NF.Market.Extensions;
using Content.Server.Cargo.Systems;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.Market;
using Content.Shared._NF.Market.BUI;
using Content.Shared._NF.Market.Events;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Materials;
using Content.Shared.Power;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._NF.Market.Systems;

public sealed partial class MarketSystem
{
    private void InitializeConsole()
    {
        SubscribeLocalEvent<EntitySoldEvent>(OnEntitySoldEvent);
        SubscribeLocalEvent<MarketConsoleComponent, BoundUIOpenedEvent>(OnConsoleUiOpened);
        SubscribeLocalEvent<MarketConsoleComponent, MarketConsoleCartMessage>(OnCartMessage);
        SubscribeLocalEvent<MarketConsoleComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnPowerChanged(EntityUid uid, MarketConsoleComponent component, ref PowerChangedEvent args)
    {
        if (args.Powered)
            return;
        _ui.CloseUi(uid, MarketConsoleUiKey.Default);
    }

    /// <summary>
    /// This event signifies that something has been sold at a cargo pallet.
    /// </summary>
    /// <param name="entitySoldEvent">The details of the event</param>
    private void OnEntitySoldEvent(ref EntitySoldEvent entitySoldEvent)
    {
        // The market lives on the grid that was sold from, not on the owning station.
        if (entitySoldEvent.Grid == EntityUid.Invalid ||
            !TryComp<CargoMarketDataComponent>(entitySoldEvent.Grid, out var market))
        {
            return;
        }

        foreach (var sold in entitySoldEvent.Sold)
        {
            UpsertEntity(market, sold);
        }
    }

    /// <summary>
    /// Recursively updates/inserts an entity and everything it contains into the cargo market.
    /// </summary>
    /// <param name="market">The market data set that will store these entities.</param>
    /// <param name="sold">The entity to add.</param>
    private void UpsertEntity(CargoMarketDataComponent market, EntityUid sold)
    {
        // Recurse through other stored/contained entities first.
        if (TryComp<MaterialStorageComponent>(sold, out var materialStorageComponent))
            UpsertMaterialStorage(market, materialStorageComponent, sold);
        if (TryComp<StorageComponent>(sold, out var storageComponent))
            UpsertStorage(market, storageComponent);
        if (TryComp<EntityStorageComponent>(sold, out var entityStorageComponent))
            UpsertEntityStorage(market, entityStorageComponent);
        if (TryComp<ItemSlotsComponent>(sold, out var itemSlotsComponent))
            UpsertItemSlots(market, itemSlotsComponent);

        // Get our prototype for this entity and insert it.
        if (!TryComp<MetaDataComponent>(sold, out var metaDataComponent))
            return;

        if (metaDataComponent.EntityPrototype == null)
            return;

        var count = 1;
        var entityPrototype = metaDataComponent.EntityPrototype;
        string? stackPrototypeId = null;

        // Get amount of items in the stack if it's a stackable item.
        // If it's a stackable item, get the singular item id instead.
        if (TryComp<StackComponent>(sold, out var stackComponent))
        {
            count = stackComponent.Count;
            stackPrototypeId = stackComponent.StackTypeId;
            var singularId = _prototypeManager.Index(stackComponent.StackTypeId).Spawn;
            if (!_prototypeManager.TryIndex<EntityPrototype>(singularId.Id, out entityPrototype))
                return;
        }

        // If this is null, probably couldnt find the stack type id.
        if (entityPrototype == null)
            return;

        // Check whitelist/blacklist for particular prototype
        if (_whitelistSystem.IsWhitelistFail(market.Whitelist, sold) ||
            _whitelistSystem.IsWhitelistPass(market.Blacklist, sold) &&
            _whitelistSystem.IsWhitelistFailOrNull(market.WhitelistOverride, sold))
        {
            return;
        }

        var estimatedPrice = _pricingSystem.GetPrice(sold) / count;

        // Increase the count in the MarketData for this entity
        // Assuming the quantity to increase is 1 for each sold entity
        market.MarketDataList.Upsert(entityPrototype.ID, count, estimatedPrice, stackPrototypeId);
    }

    /// <summary>
    /// Recursively updates or inserts market data for entities contained within an EntityStorageComponent.
    /// </summary>
    private void UpsertEntityStorage(CargoMarketDataComponent marketDataComponent, EntityStorageComponent entityStorageComponent)
    {
        foreach (var entityUid in entityStorageComponent.Contents.ContainedEntities)
            UpsertEntity(marketDataComponent, entityUid);
    }

    /// <summary>
    /// Recursively updates or inserts market data for entities contained within an ItemSlotsComponent.
    /// </summary>
    private void UpsertItemSlots(CargoMarketDataComponent marketDataComponent, ItemSlotsComponent itemSlotsComponent)
    {
        foreach (var slot in itemSlotsComponent.Slots.Values)
        {
            if (slot.Item is not { Valid: true } entityUid)
                continue;

            UpsertEntity(marketDataComponent, entityUid);
        }
    }

    /// <summary>
    /// Recursively checks the contents of the storage.
    /// </summary>
    private void UpsertStorage(CargoMarketDataComponent marketDataComponent, StorageComponent storageComponent)
    {
        foreach (var entityUid in storageComponent.Container.ContainedEntities.ToArray())
            UpsertEntity(marketDataComponent, entityUid);
    }

    /// <summary>
    /// Inserts market data for all materials contained within a MaterialStorageComponent.
    /// </summary>
    private void UpsertMaterialStorage(CargoMarketDataComponent marketDataComponent, MaterialStorageComponent materialStorageComponent, EntityUid sold)
    {
        foreach (var (materialProto, amount) in materialStorageComponent.Storage)
        {
            if (!_prototypeManager.TryIndex(materialProto, out var material))
            {
                Log.Error("Failed to index material prototype " + materialProto);
                continue;
            }

            if (amount <= 0
                || material.StackEntity == null
                || !_prototypeManager.TryIndex(material.StackEntity, out var entProto)
                || !entProto.TryGetComponent<PhysicalCompositionComponent>(out var composition, _componentFactory)
                || !entProto.TryGetComponent<StackComponent>(out var stack, _componentFactory))
            {
                continue;
            }

            var materialPerStack = composition.MaterialComposition[material.ID];
            var amountToSpawn = amount / materialPerStack;
            var price = material.Price * materialPerStack;

            if (amountToSpawn <= 0)
                continue;

            var overflowMaterial = amount - amountToSpawn * materialPerStack;
            _sharedMaterialStorageSystem.TrySetMaterialAmount(sold, materialProto, overflowMaterial, materialStorageComponent);

            // Increase the count in the MarketData for this material
            marketDataComponent.MarketDataList.Upsert(entProto.ID, amountToSpawn, price, stack.StackTypeId);
        }
    }

    /// <summary>
    /// Calculates the total number of entities in the market data list, taking into account the maximum stack count for stackable items.
    /// </summary>
    /// <param name="marketDataList">The list of market data to calculate the total entity count from.</param>
    /// <returns>The total number of entities in the market data list.</returns>
    public int CalculateEntityAmount(List<MarketData> marketDataList)
    {
        var count = 0;

        foreach (var data in marketDataList)
        {
            if (data.StackPrototype != null && _prototypeManager.TryIndex(data.StackPrototype, out var stackPrototype))
            {
                var maxStackCount = stackPrototype.MaxCount;
                if (maxStackCount != null)
                    count += (int)Math.Ceiling((double)data.Quantity / int.Max(1, maxStackCount.Value)); // Ensure denominator is positive
                else
                    count += 1;
            }
            else
            {
                // Non-stack goods take one entity slot per unit.
                count += Math.Max(1, data.Quantity);
            }
        }

        return count;
    }

    /// <summary>
    /// Calculates the amount of items that can fit within an entity's worth of space for a given item type.
    /// </summary>
    /// <param name="data">The item type to calculate.</param>
    /// <returns>The number of items that can fit within an entity's worth of space. Null if infinite.</returns>
    public int? GetAmountPerEntitySpace(MarketData data)
    {
        if (data.StackPrototype != null && _prototypeManager.TryIndex(data.StackPrototype, out var stackPrototype))
        {
            var maxStackCount = stackPrototype.MaxCount;
            if (maxStackCount != null)
                return int.Max(1, maxStackCount.Value); // Ensure amount is positive.
            else
                return null; // Infinity.
        }
        else
        {
            return 1;
        }
    }

    /// <summary>
    /// Occurs whenever something is added to the cart.
    /// If args.Amount is too high it will automatically be clamped to the maximum amount possible.
    /// This also prevents desync if there are two different consoles.
    /// </summary>
    private void OnCartMessage(
        EntityUid consoleUid,
        MarketConsoleComponent consoleComponent,
        ref MarketConsoleCartMessage args)
    {
        if (args.Actor is not { Valid: true })
            return;

        // Try to get the EntityPrototype that matches marketData.Prototype
        var itemPrototype = args.ItemPrototype;
        if (itemPrototype == null || !_prototypeManager.TryIndex<EntityPrototype>(itemPrototype, out var prototype))
            return; // Skip this iteration if the prototype was not found

        // No data set for market data on this grid, can't update cart, no data.
        if (Transform(consoleUid).GridUid is not { } gridUid || !TryComp<CargoMarketDataComponent>(gridUid, out var market))
            return;

        var marketMultiplier = 1.0f;
        if (TryComp<MarketModifierComponent>(consoleUid, out var priceMod))
            marketMultiplier = priceMod.Mod;

        var marketData = market.MarketDataList;
        if (args.RemoveFromCart)
        {
            consoleComponent.CartDataList.Move(marketData, prototype.ID);
        }
        else
        {
            var maxQuantityToWithdraw = marketData.GetMaxQuantityToWithdraw(prototype);
            var toWithdraw = Math.Max(args.Amount, 0);
            toWithdraw = Math.Min(toWithdraw, maxQuantityToWithdraw);

            var existing = FindMarketDataByPrototype(marketData, itemPrototype);
            if (existing == null)
                return;

            // Calculate maximum we can fit.
            var entityAmount = CalculateEntityAmount(consoleComponent.CartDataList);
            var amountPerEntity = GetAmountPerEntitySpace(existing);

            // Finite stack size, limit our withdrawal.
            if (amountPerEntity != null)
            {
                var amountLeft = (30 - entityAmount) * amountPerEntity.Value;

                var existingCart = FindMarketDataByPrototype(consoleComponent.CartDataList, itemPrototype);
                if (existingCart != null)
                {
                    // Find if there's a partially filled entity in the cart.
                    var quantityMod = existingCart.Quantity % amountPerEntity.Value;
                    if (quantityMod != 0)
                        amountLeft += amountPerEntity.Value - quantityMod;
                }
                amountLeft = int.Max(0, amountLeft); // If we're over the limit as-is, don't move anything.
                toWithdraw = int.Min(toWithdraw, amountLeft);
            }

            marketData.Upsert(existing.Prototype, -toWithdraw, existing.Price, existing.StackPrototype);
            consoleComponent.CartDataList.Upsert(existing.Prototype, toWithdraw, existing.Price, existing.StackPrototype);
        }

        RefreshState(
            consoleUid,
            marketMultiplier,
            consoleComponent);
    }

    /// <summary>
    /// Finds a MarketData item in the list that has the same prototype.
    /// </summary>
    /// <param name="marketDataList">The list of market data to search in</param>
    /// <param name="prototypeId">The prototype ID to search for</param>
    /// <returns>The MarketData item with the matching prototype, or null if not found.</returns>
    public MarketData? FindMarketDataByPrototype(List<MarketData> marketDataList, string prototypeId)
    {
        foreach (var marketData in marketDataList)
        {
            if (marketData.Prototype == prototypeId)
                return marketData;
        }
        return null;
    }

    private void OnConsoleUiOpened(EntityUid uid, MarketConsoleComponent component, BoundUIOpenedEvent args)
    {
        if (args.Actor is not { Valid: true })
            return;

        var marketMultiplier = 1.0f;
        if (TryComp<MarketModifierComponent>(uid, out var priceMod))
            marketMultiplier = priceMod.Mod;

        RefreshState(uid,
            marketMultiplier,
            component);
    }

    private void RefreshState(
        EntityUid consoleUid,
        float marketMultiplier,
        MarketConsoleComponent? component)
    {
        if (!Resolve(consoleUid, ref component))
            return;

        // Ensures that when this console is no longer attached to a grid and is powered somehow, it won't work.
        if (Transform(consoleUid).GridUid is not { } gridUid)
            return;

        // Get the market data for this grid.
        var cartData = component.CartDataList;
        var marketData = new List<MarketData>();

        if (TryComp<CargoMarketDataComponent>(gridUid, out var market))
            marketData = market.MarketDataList;

        var cartBalance = MarketDataExtensions.GetMarketValue(cartData, marketMultiplier);

        var newState = new MarketConsoleInterfaceState(
            marketMultiplier,
            marketData,
            cartData,
            cartBalance,
            true, // TODO add enable/disable functionality
            component.TransactionCost,
            CalculateEntityAmount(cartData)
        );
        _ui.SetUiState(consoleUid, MarketConsoleUiKey.Default, newState);
    }
}
