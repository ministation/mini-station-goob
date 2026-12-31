// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Shuttles.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Shuttles.UI;

[UsedImplicitly]
public sealed class ShuttleAmmoSiloBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private ShuttleAmmoSiloMenu? _menu;

    protected override void Open()
    {
        base.Open();
        _menu = this.CreateWindow<ShuttleAmmoSiloMenu>();
        _menu.OnEjectPressed += item => SendMessage(new ShuttleAmmoSiloEjectMessage(item));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ShuttleAmmoSiloBuiState msg)
            _menu?.Update(msg);
    }
}
