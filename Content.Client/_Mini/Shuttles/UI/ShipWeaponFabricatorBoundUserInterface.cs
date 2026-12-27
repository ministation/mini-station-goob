// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.Shuttles.UI;

[UsedImplicitly]
public sealed class ShipWeaponFabricatorBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private ShipWeaponFabricatorMenu? _menu;

    public ShipWeaponFabricatorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindowCenteredRight<ShipWeaponFabricatorMenu>();
        _menu.SetEntity(Owner);
        _menu.OnEjectPressed += () => SendMessage(new ShipWeaponFabricatorEjectMessage());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is ShipWeaponFabricatorBuiState s)
            _menu?.UpdateState(s);
    }
}
