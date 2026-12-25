// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._NF.Shipyard.UI;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Events;
using Robust.Client.UserInterface;

namespace Content.Client._NF.Shipyard.BUI;

public sealed class ShipyardConsoleBoundUserInterface : BoundUserInterface
{
    private ShipyardConsoleMenu? _menu;

    public ShipyardConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<ShipyardConsoleMenu>();
        _menu.OnPurchase += (vessel, recall) => SendMessage(new ShipyardConsolePurchaseMessage(vessel, recall));
        _menu.OnRecall += (vessel, slot) => SendMessage(new ShipyardConsolePurchaseMessage(vessel, true, slot));
        _menu.OnSell += (vessel, slot, price) => SendMessage(new ShipyardConsoleSellMessage(vessel, slot, price));
        _menu.OnRepair += (vessel, slot, cost) => SendMessage(new ShipyardConsoleRepairMessage(vessel, slot, cost));
        _menu.OnUpgrade += (vessel, slot, kind, tier, cost) =>
            SendMessage(new ShipyardConsoleUpgradeMessage(vessel, slot, kind, tier, cost));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage state)
    {
        base.ReceiveMessage(state);

        if (state is ShipyardConsoleInterfaceState shipyardState)
            _menu?.UpdateState(shipyardState);
    }
}
