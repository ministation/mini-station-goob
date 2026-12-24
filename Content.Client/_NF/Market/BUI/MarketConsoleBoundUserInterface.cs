// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Mini.Payroll.UI;
using Content.Client._NF.Market.UI;
using Content.Shared._Mini.Payroll;
using Content.Shared._NF.Market.BUI;
using Content.Shared._NF.Market.Events;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._NF.Market.BUI;

[UsedImplicitly]
public sealed class MarketConsoleBoundUserInterface : BoundUserInterface, IPayrollView
{
    private readonly PayrollUiSystem _payrollUi;
    private MarketMenu? _menu;
    private bool _payrollAttached;

    [ViewVariables]
    public int BankBalance { get; private set; }

    public PayrollAction View => PayrollAction.Shop;

    public NetEntity Pda => EntMan.GetNetEntity(Owner);

    public MarketConsoleBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        _payrollUi = EntMan.System<PayrollUiSystem>();
    }

    protected override void Open()
    {
        base.Open();

        _menu = this.CreateWindow<MarketMenu>();
        _menu.OnAddToCart += OnAddToCart;
        _menu.OnRemoveFromCart += OnRemoveFromCart;
        _menu.OnPurchaseCart += OnPurchaseCart;

        _payrollUi.Attach(this);
        _payrollAttached = true;
        _payrollUi.RequestRefresh(Pda, View);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not MarketConsoleInterfaceState uiState || _menu == null)
            return;

        _menu.UpdateState(uiState);

        if (!_payrollAttached)
        {
            _payrollUi.Attach(this);
            _payrollAttached = true;
        }

        _payrollUi.RequestRefresh(Pda, View);
    }

    public void ApplyState(PayrollStateEvent state)
    {
        if (state.View != PayrollAction.Shop || state.Pda != Pda)
            return;

        BankBalance = state.Credits;
        _menu?.SetBalance(state.Credits);
    }

    public void Clear()
    {
        BankBalance = 0;
        _menu?.ClearBalance();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _payrollAttached)
        {
            _payrollAttached = false;
            _payrollUi.Detach(this);
        }

        _menu = null;
        base.Dispose(disposing);
    }

    private void OnAddToCart(string prototypeId, int amount) =>
        SendMessage(new MarketConsoleCartMessage(amount, prototypeId));

    private void OnRemoveFromCart(string prototypeId) =>
        SendMessage(new MarketConsoleCartMessage(0, prototypeId, true));

    private void OnPurchaseCart() => SendMessage(new MarketPurchaseMessage());
}