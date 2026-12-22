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
        _menu.OnPurchase += vessel => SendMessage(new ShipyardConsolePurchaseMessage(vessel));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ShipyardConsoleInterfaceState shipyardState)
            _menu?.UpdateState(shipyardState);
    }
}
