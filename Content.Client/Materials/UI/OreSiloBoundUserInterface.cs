// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Materials.OreSilo;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Materials.UI;

[UsedImplicitly]
public sealed class OreSiloBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private OreSiloMenu? _menu;

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<OreSiloMenu>();
        _menu.SetEntity(Owner);

        _menu.OnClientEntryPressed += netEnt =>
        {
            SendPredictedMessage(new ToggleOreSiloClientMessage(netEnt));
        };

        // Кнопки массового управления: клиент только отправляет запрос, всё делает сервер.
        // SendMessage (а не SendPredictedMessage): клиент не предсказывает перенос материалов.
        _menu.OnConnectAllPressed += () =>
        {
            SendMessage(new ConnectAllOreSiloClientsMessage());
        };

        _menu.OnDisconnectAllPressed += () =>
        {
            SendMessage(new DisconnectAllOreSiloClientsMessage());
        };
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not OreSiloBuiState msg)
            return;
        _menu?.Update(msg);
    }
}
