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

    public void RequestRepair(string vessel, int slot)
    {
        RaiseNetworkEvent(new ShipyardShopRepairRequestEvent(vessel, slot));
    }
}
