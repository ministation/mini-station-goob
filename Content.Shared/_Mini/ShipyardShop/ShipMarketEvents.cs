// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._Mini.ShipyardShop;

/// <summary>Client request to list a stored vessel on the ship market for the given price.</summary>
[Serializable, NetSerializable]
public sealed class ShipMarketListRequestEvent : EntityEventArgs
{
    public string Vessel { get; }
    public int Slot { get; }
    public int Price { get; }

    public ShipMarketListRequestEvent(string vessel, int slot, int price)
    {
        Vessel = vessel;
        Slot = slot;
        Price = price;
    }
}

/// <summary>Client request to cancel the sender's listing of a stored vessel.</summary>
[Serializable, NetSerializable]
public sealed class ShipMarketCancelRequestEvent : EntityEventArgs
{
    public string Vessel { get; }
    public int Slot { get; }

    public ShipMarketCancelRequestEvent(string vessel, int slot)
    {
        Vessel = vessel;
        Slot = slot;
    }
}

/// <summary>
/// Client request to buy a listing the buyer confirmed. <see cref="ListingId"/> and <see cref="Price"/>
/// must match the current listing, so a replaced or repriced listing cannot be bought by mistake.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShipMarketPurchaseRequestEvent : EntityEventArgs
{
    public NetUserId Seller { get; }
    public string Vessel { get; }
    public int Slot { get; }
    public int Price { get; }
    public Guid ListingId { get; }

    public ShipMarketPurchaseRequestEvent(NetUserId seller, string vessel, int slot, int price, Guid listingId)
    {
        Seller = seller;
        Vessel = vessel;
        Slot = slot;
        Price = price;
        ListingId = listingId;
    }
}

/// <summary>Client request to refresh the ship market.</summary>
[Serializable, NetSerializable]
public sealed class ShipMarketOpenRequestEvent : EntityEventArgs
{
}

/// <summary>Market state for one player: personal balance, active listings and an optional result message.</summary>
[Serializable, NetSerializable]
public sealed class ShipMarketStateEvent : EntityEventArgs
{
    public int Credits { get; }
    public List<ShipMarketListing> Listings { get; }
    public string? Message { get; }
    public bool Success { get; }

    public ShipMarketStateEvent(int credits, List<ShipMarketListing> listings, string? message = null, bool success = false)
    {
        Credits = credits;
        Listings = listings;
        Message = message;
        Success = success;
    }
}

/// <summary>One stored vessel offered for sale on the ship market.</summary>
[Serializable, NetSerializable]
public sealed class ShipMarketListing
{
    public NetUserId Seller { get; }
    public string SellerName { get; }
    public string Vessel { get; }
    public string Name { get; }
    public int Slot { get; }
    public int Price { get; }
    /// <summary>Saved damage rounded up, 0 when intact.</summary>
    public int Damage { get; }
    /// <summary>Share of hull durability lost: 1..100 when damaged, 0 when intact.</summary>
    public int DamagePercent { get; }
    public Guid ListingId { get; }

    public ShipMarketListing(NetUserId seller, string sellerName, string vessel, string name, int slot, int price,
        int damage, Guid listingId, int damagePercent = 0)
    {
        Seller = seller;
        SellerName = sellerName;
        Vessel = vessel;
        Name = name;
        Slot = slot;
        Price = price;
        Damage = damage;
        DamagePercent = damagePercent;
        ListingId = listingId;
    }
}
