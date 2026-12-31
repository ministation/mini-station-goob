// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Server._NF.Shipyard.Systems;
using Content.Shared._Mini.ShipyardShop;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._Mini.ShipyardShop;

public sealed partial class ShipyardShopSystem
{
    private static readonly ResPath Escrow = new("/Shipyard/Trades");
    private readonly Dictionary<(NetUserId Seller, string Vessel, int Slot), ShipMarketListing> _listings = new();

    private void InitializeMarket()
    {
        SubscribeNetworkEvent<ShipMarketOpenRequestEvent>((msg, args) => HandleMarket(msg, args.SenderSession));
        SubscribeNetworkEvent<ShipMarketListRequestEvent>((msg, args) => HandleMarket(msg, args.SenderSession));
        SubscribeNetworkEvent<ShipMarketCancelRequestEvent>((msg, args) => HandleMarket(msg, args.SenderSession));
        SubscribeNetworkEvent<ShipMarketPurchaseRequestEvent>((msg, args) => HandleMarket(msg, args.SenderSession));
        RecoverTrades();
    }

    private bool Busy(NetUserId user) => _modifying.Contains(user) || _shipyard.IsBusy(user.UserId);

    private async void HandleMarket(EntityEventArgs request, ICommonSession session)
    {
        var user = session.UserId;
        try
        {
            string? result = null;
            if (Busy(user))
                result = "shipyard-shop-busy";
            else if (request is ShipMarketListRequestEvent list)
                result = ListShip(user, session.Name, list) == null ? "ship-market-stale" : null;
            else if (request is ShipMarketCancelRequestEvent cancel)
            {
                if (!_listings.Remove((user, cancel.Vessel, cancel.Slot), out var lot))
                    result = "ship-market-stale";
                else
                    _shipyard.ListedShips.Remove(ShipyardSystem.Slot(user.UserId, lot.Vessel, lot.Slot));
            }
            else if (request is ShipMarketPurchaseRequestEvent buy)
            {
                result = await PurchaseShip(user, buy);
                if (result == null)
                {
                    if (_players.TryGetSessionById(buy.Seller, out var seller))
                    {
                        await SendState(seller);
                        await SendMarket(seller, "ship-market-sold", true);
                    }
                    await SendState(session);
                }
            }

            var changed = request is not ShipMarketOpenRequestEvent;
            await SendMarket(session, result ?? (changed ? "ship-market-done" : null), result == null);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Ship market request failed for {user}: {e}");
            if (_players.TryGetSessionById(user, out var current) && current == session)
                RaiseNetworkEvent(new ShipMarketStateEvent(0, _listings.Values.ToList(), Loc.GetString("shipyard-shop-error"), false), session);
        }
    }

    private async Task SendMarket(ICommonSession session, string? message, bool success)
    {
        var wallet = await _db.ChangePayrollBalance(session.UserId.UserId, false, 0);
        if (_players.TryGetSessionById(session.UserId, out var current) && current == session)
            RaiseNetworkEvent(new ShipMarketStateEvent(wallet?.Credits ?? 0, _listings.Values.ToList(),
                message == null ? null : Loc.GetString(message), success), session);
    }

    internal ShipMarketListing? ListShip(NetUserId seller, string sellerName, ShipMarketListRequestEvent msg)
    {
        if (msg.Price is < ShipMarketLimits.MinPrice or > ShipMarketLimits.MaxPrice ||
            FindStored(seller.UserId, msg.Vessel, msg.Slot) is not { } file ||
            !_prototypes.TryIndex<VesselPrototype>(file.Vessel, out var proto) || proto.Abstract ||
            ReadSnapshot(file.Path) is not { } root)
            return null;

        var damage = GetStoredDamage(root, _prototypes, out var hullDamage);
        var damagePercent = _shipyard.GetStoredDamagePercent(root, proto, hullDamage, damage);
        var lot = new ShipMarketListing(seller, sellerName, file.Vessel, LocalizedVesselName(file.Vessel),
            file.Slot, msg.Price, (int) Math.Ceiling(damage), Guid.NewGuid(), damagePercent);
        _listings.Add((seller, file.Vessel, file.Slot), lot);
        _shipyard.ListedShips.Add(file.Path);
        return lot;
    }

    internal async Task<string?> PurchaseShip(NetUserId buyer, ShipMarketPurchaseRequestEvent msg)
    {
        var seller = msg.Seller;
        var key = (seller, msg.Vessel, msg.Slot);
        if (buyer == seller || !_listings.TryGetValue(key, out var lot) ||
            lot.ListingId != msg.ListingId || lot.Price != msg.Price)
            return "ship-market-stale";
        if (Busy(buyer) || Busy(seller))
            return "shipyard-shop-busy";
        if (_shipyard.TradeDestination(buyer.UserId, lot.Vessel) is not { } target)
            return "ship-market-full";

        var source = ShipyardSystem.Slot(seller.UserId, lot.Vessel, lot.Slot);
        var files = _resources.UserData;
        var id = Guid.NewGuid();
        var pending = Escrow / $"{id:N}_{buyer.UserId:N}_{seller.UserId:N}_{source.Filename}";
        files.CreateDir(target.Directory);
        files.CreateDir(Escrow);
        files.Rename(source, pending);
        _shipyard.Trading.Add(seller.UserId);
        _shipyard.Trading.Add(buyer.UserId);
        try
        {
            var paid = await _db.TransferShipCredits(buyer.UserId, seller.UserId, lot.Price, id);
            files.Rename(pending, paid ? target : source);
            if (!paid)
                return "ship-market-unpaid";

            _sawmill.Info($"Ship trade {id}: {source} -> {target} for {lot.Price} credits");
            return null;
        }
        finally
        {
            // A failed commit may have reached the DB. Never guess which hangar owns the ship.
            if (files.Exists(pending))
                RecoverTrade(pending, id, buyer.UserId, seller.UserId, source, target);
            else
            {
                _shipyard.Trading.Remove(seller.UserId);
                _shipyard.Trading.Remove(buyer.UserId);
            }
            if (!files.Exists(source))
            {
                _listings.Remove(key);
                _shipyard.ListedShips.Remove(source);
            }
        }
    }

    // The escrow filename survives a restart between the wallet commit and delivery.
    private void RecoverTrades()
    {
        var files = _resources.UserData;
        if (!files.Exists(Escrow))
            return;

        foreach (var name in files.DirectoryEntries(Escrow).ToArray())
        {
            var parts = name.Split('_', 4);
            if (parts.Length != 4 || !Guid.TryParseExact(parts[0], "N", out var id) ||
                !Guid.TryParseExact(parts[1], "N", out var buyer) || !Guid.TryParseExact(parts[2], "N", out var seller) ||
                !ShipyardSystem.TryParseFileName(parts[3], out var vessel, out var slot))
                continue;

            _shipyard.Trading.Add(buyer);
            _shipyard.Trading.Add(seller);
            RecoverTrade(Escrow / name, id, buyer, seller, ShipyardSystem.Slot(seller, vessel, slot),
                ShipyardSystem.Slot(buyer, vessel));
        }
    }

    private async void RecoverTrade(ResPath pending, Guid id, Guid buyer, Guid seller, ResPath source, ResPath target)
    {
        try
        {
            var paid = await _db.IsShipTradePaid(buyer, id);
            _resources.UserData.Rename(pending, paid ? target : source);
            _shipyard.Trading.Remove(buyer);
            _shipyard.Trading.Remove(seller);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Ship trade {pending} remains in escrow; hangars locked until recovery: {e}");
        }
    }
}
