// SPDX-License-Identifier: AGPL-3.0-or-later


using Content.Client.Administration.UI.Tabs.AdminTab;
using Content.Client.Eui;
using Content.Shared._Mini.ERT;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Client._Mini.ERT;

[UsedImplicitly]
public sealed class AdminErtEui : BaseEui
{
    private readonly ERTCallWindow _window;

    public AdminErtEui()
    {
        _window = new ERTCallWindow();
        _window.OnClose += () => SendMessage(new AdminErtEuiMsg.Close());
    }

    public override void Opened()
    {
        _window.OpenCentered();
    }

    public override void Closed()
    {
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        // no state currently
    }
}
