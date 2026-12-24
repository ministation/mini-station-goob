// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._NF.CrateMachine;
using Content.Server._NF.Market.Components;
using Content.Server._NF.Market.Extensions;
using Content.Shared._NF.Bank.Components;
using Content.Shared._NF.CrateMachine.Components;
using Content.Shared._NF.Market;
using Content.Shared._NF.Market.Components;
using Content.Shared._NF.Market.Events;
using Robust.Shared.Audio;

namespace Content.Server._NF.Market.Systems;

public sealed partial class MarketSystem
{
    private void InitializeCrateMachine()
    {
        SubscribeLocalEvent<MarketConsoleComponent, MarketPurchaseMessage>(OnMarketConsolePurchaseCrateMessage);
        SubscribeLocalEvent<CrateMachineComponent, CrateMachineOpenedEvent>(OnCrateMachineOpened);
    }

    private void OnMarketConsolePurchaseCrateMessage(EntityUid consoleUid,
        MarketConsoleComponent component,
        ref MarketPurchaseMessage args)
    {
        if (args.Actor is not { Valid: true } player)
            return;

        var marketMod = 1f;
        if (TryComp<MarketModifierComponent>(consoleUid, out var marketModComponent))
            marketMod = marketModComponent.Mod;

        if (component.CartDataList.Count == 0)
        {
            ConsolePopup(consoleUid, player, Loc.GetString("market-no-cart-found"));
            PlayMarketSound(component.ErrorSound, consoleUid);
            return;
        }

        if (!_crateMachine.FindNearestUnoccupied(consoleUid, component.MaxCrateMachineDistance, out _))
        {
            ConsolePopup(consoleUid, player, Loc.GetString("market-no-crate-machine-available"));
            PlayMarketSound(component.ErrorSound, consoleUid);
            return;
        }

        var cartBalance = Math.Max(0, MarketDataExtensions.GetMarketValue(component.CartDataList, marketMod)) + component.TransactionCost;

        // Payroll TryPurchase ignores non-positive prices, so deliver a free order directly.
        if (cartBalance <= 0)
        {
            if (TryDeliverCrate(consoleUid, player, cartBalance, out var freeError))
                PlayMarketSound(component.SuccessSound, consoleUid);
            else if (freeError != null)
            {
                ConsolePopup(consoleUid, player, freeError);
                PlayMarketSound(component.ErrorSound, consoleUid);
            }
            return;
        }

        var notified = false;
        _payroll.TryPurchase(player, cartBalance, () =>
        {
            if (TryDeliverCrate(consoleUid, player, cartBalance, out var error))
            {
                PlayMarketSound(component.SuccessSound, consoleUid);
                return true;
            }

            if (error != null)
            {
                ConsolePopup(consoleUid, player, error);
                PlayMarketSound(component.ErrorSound, consoleUid);
                notified = true;
            }
            return false;
        }, onError: reason =>
        {
            if (!Exists(player) || TerminatingOrDeleted(consoleUid))
                return;

            if (notified)
                return;

            var message = reason == Loc.GetString("payroll-insufficient")
                ? Loc.GetString("market-insufficient-funds")
                : reason;
            ConsolePopup(consoleUid, player, message);
            PlayMarketSound(component.ErrorSound, consoleUid);
        });
    }

    /// <summary>
    /// Re-validates the console, player, cart and crate machine after the debit, then hands the cart to the machine.
    /// </summary>
    private bool TryDeliverCrate(EntityUid consoleUid, EntityUid player, int expectedTotal, out string? error)
    {
        error = null;

        if (TerminatingOrDeleted(consoleUid) || !Exists(player) ||
            !TryComp<MarketConsoleComponent>(consoleUid, out var consoleComponent))
        {
            return false;
        }

        if (consoleComponent.CartDataList.Count == 0)
        {
            error = Loc.GetString("market-no-cart-found");
            return false;
        }

        var marketMod = 1f;
        if (TryComp<MarketModifierComponent>(consoleUid, out var priceMod))
            marketMod = priceMod.Mod;

        var cartBalance = Math.Max(0, MarketDataExtensions.GetMarketValue(consoleComponent.CartDataList, marketMod)) + consoleComponent.TransactionCost;
        if (cartBalance != expectedTotal)
            return false;

        if (!_crateMachine.FindNearestUnoccupied(consoleUid, consoleComponent.MaxCrateMachineDistance, out var machineUid) ||
            !TryComp<CrateMachineComponent>(machineUid.Value, out var machineComp) ||
            !TryComp<MarketItemSpawnerComponent>(machineUid.Value, out var itemSpawner))
        {
            error = Loc.GetString("market-no-crate-machine-available");
            return false;
        }

        itemSpawner.ItemsToSpawn = consoleComponent.CartDataList;
        consoleComponent.CartDataList = [];
        _crateMachine.OpenFor(machineUid.Value, machineComp);
        RefreshState(consoleUid, marketMod, consoleComponent);
        return true;
    }

    private void SpawnCrateItems(List<MarketData> spawnList, EntityUid targetCrate)
    {
        var coordinates = Transform(targetCrate).Coordinates;
        foreach (var data in spawnList)
        {
            if (data.StackPrototype != null && _prototypeManager.TryIndex(data.StackPrototype, out var stackPrototype))
            {
                var entityList = _stackSystem.SpawnMultipleAtPosition(stackPrototype, data.Quantity, coordinates);
                foreach (var entity in entityList)
                {
                    _crateMachine.InsertIntoCrate(entity, targetCrate);
                }
            }
            else
            {
                for (var i = 0; i < data.Quantity; i++)
                {
                    var spawn = Spawn(data.Prototype, coordinates);
                    _crateMachine.InsertIntoCrate(spawn, targetCrate);
                }
            }
        }
    }

    private void OnCrateMachineOpened(EntityUid uid, CrateMachineComponent component, CrateMachineOpenedEvent args)
    {
        if (!TryComp<MarketItemSpawnerComponent>(uid, out var itemSpawner) || itemSpawner.ItemsToSpawn.Count == 0)
            return;

        var targetCrate = _crateMachine.SpawnCrate(uid, component);
        SpawnCrateItems(itemSpawner.ItemsToSpawn, targetCrate);
        itemSpawner.ItemsToSpawn = [];
    }

    private void ConsolePopup(EntityUid consoleUid, EntityUid player, string text)
    {
        _popup.PopupEntity(text, consoleUid, player);
    }

    private void PlayMarketSound(SoundSpecifier? sound, EntityUid consoleUid)
    {
        _audio.PlayPvs(sound, consoleUid, AudioParams.Default.WithMaxDistance(5f));
    }
}