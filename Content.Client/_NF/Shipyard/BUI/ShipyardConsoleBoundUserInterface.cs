// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._NF.Shipyard.UI;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Events;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;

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
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage state)
    {
        base.ReceiveMessage(state);

        if (state is ShipyardConsoleInterfaceState shipyardState)
            _menu?.UpdateState(shipyardState);
    }
}
