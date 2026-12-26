// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Mini.ShipyardShop;

namespace Content.Client._Mini.ShipyardShop;

/// <summary>Client side state and requests for the lobby shop's shipyard tab.</summary>
public sealed class ShipyardShopUiSystem : EntitySystem
{
    private ShipyardShopStateEvent? _state;

    public event Action? StateChanged;

    public ShipyardShopStateEvent? State => _state;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<ShipyardShopStateEvent>(OnState);
    }

    private void OnState(ShipyardShopStateEvent ev)
    {
        _state = ev;
        StateChanged?.Invoke();
    }

    public void RequestState()
    {
        RaiseNetworkEvent(new ShipyardShopOpenRequestEvent());
    }

    public void RequestUpgrade(ShipyardShopVesselEntry vessel, ShipyardUpgrade kind)
    {
        var targetTier = kind switch
        {
            ShipyardUpgrade.Shield => vessel.ShieldTier,
            ShipyardUpgrade.Armament => vessel.ArmamentTier + 1,
            _ => vessel.EngineTier + 1,
        };
        var cost = kind switch
        {
            ShipyardUpgrade.Shield => vessel.ShieldCost,
            ShipyardUpgrade.Armament => vessel.ArmamentCost,
            _ => vessel.EngineCost,
        };
        RaiseNetworkEvent(new ShipyardUpgradeRequestEvent(vessel.Vessel, vessel.Slot, kind,
            targetTier, cost));
    }

    public void RequestRepair(string vessel, int slot)
    {
        RaiseNetworkEvent(new ShipyardShopRepairRequestEvent(vessel, slot));
    }
}
