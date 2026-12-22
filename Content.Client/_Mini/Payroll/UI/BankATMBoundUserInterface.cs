// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;

namespace Content.Client._Mini.Payroll.UI;

public sealed class BankATMWindow : FancyWindow
{
    public BankATMWindow()
    {
        Title = Loc.GetString("payroll-bank-atm-title");
        SetSize = new Vector2(560, 420);
        MinSize = new Vector2(534, 360);
    }
}

/// <summary>
/// Opens the same personal bank view as the PDA cartridge. Account data still arrives only
/// through the private PayrollStateEvent channel.
/// </summary>
public sealed class BankATMBoundUserInterface : BoundUserInterface
{
    public BankATMBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<BankATMWindow>();
        var ui = new PayrollBankUi();
        ui.Setup(this, Owner);
        window.ContentsContainer.AddChild(ui.GetUIFragmentRoot());
    }
}
