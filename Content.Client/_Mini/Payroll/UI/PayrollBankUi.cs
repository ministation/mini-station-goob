// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Client.Message;
using Content.Client.UserInterface.Fragments;
using Content.Shared._Mini.Payroll;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

/// <summary>
/// Standard PDA cartridge UI for the personal bank. Private data arrives only through
/// PayrollStateEvent; the shared cartridge state carries no account data at all.
/// </summary>
public sealed partial class PayrollBankUi : UIFragment
{
    private ScrollContainer? _view;

    public override Control GetUIFragmentRoot() => _view!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _view?.Dispose();
        var entMan = IoCManager.Resolve<IEntityManager>();
        var system = entMan.System<PayrollUiSystem>();
        var pda = entMan.GetNetEntity(userInterface.Owner);
        var view = new PayrollBankView(system, pda);
        _view = new ScrollContainer
        {
            HScrollEnabled = false,
            VerticalExpand = true,
            Children = { view },
        };
        system.Open(view);
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        // Account data never travels through shared BUI state.
    }
}

public sealed class PayrollBankView : BoxContainer, IPayrollView
{
    private readonly PayrollUiSystem _system;
    private readonly PanelContainer _bankBadge;
    private readonly Label _bankBadgeLabel;
    private readonly BoxContainer _balanceIconHost;
    private readonly CreditIcon _creditBalanceIcon;
    private readonly TelecrystalIcon _telecrystalBalanceIcon;
    private readonly Label _balanceValue;
    private readonly BoxContainer _salaryIconHost;
    private readonly CreditIcon _creditSalaryIcon;
    private readonly TelecrystalIcon _telecrystalSalaryIcon;
    private readonly Label _salaryValue;
    private readonly Label _shiftRateValue;
    private readonly BoxContainer _actionsBody;
    private readonly BoxContainer _creditsActions;
    private readonly BoxContainer _taipanActions;
    private readonly BoxContainer _telecrystalActions;
    private readonly Label _bankCoinsLabel;
    private readonly RichTextLabel _message;
    private readonly SpinBox _creditsInput;
    private readonly Button _withdrawCredits;
    private readonly Button _depositCredits;
    private readonly Button _depositTelecrystals;
    private readonly SpinBox _telecrystalInput;
    private readonly Button _withdrawTelecrystals;
    private readonly SpinBox _topUpTelecrystalInput;
    private readonly Button _topUpTelecrystals;

    private bool _hasData;
    private bool _isTaipan;
    private int _tcRemaining;

    public PayrollAction View => PayrollAction.Bank;
    public NetEntity Pda { get; }

    public PayrollBankView(PayrollUiSystem system, NetEntity pda)
    {
        _system = system;
        Pda = pda;

        Orientation = LayoutOrientation.Vertical;
        HorizontalExpand = true;
        VerticalExpand = true;
        SeparationOverride = 8;
        Margin = new Thickness(6, 4);

        _creditBalanceIcon = new CreditIcon(PayrollControls.BalanceIconSize);
        _telecrystalBalanceIcon = new TelecrystalIcon(PayrollControls.BalanceIconSize);
        _creditSalaryIcon = new CreditIcon(PayrollControls.CurrencyIconSize);
        _telecrystalSalaryIcon = new TelecrystalIcon(PayrollControls.CurrencyIconSize);

        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        header.AddChild(new Label
        {
            Text = Loc.GetString("payroll-bank-header"),
            StyleClasses = { "LabelHeading" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _bankBadge = new PanelContainer
        {
            Visible = false,
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = PayrollControls.AccentColor.WithAlpha(0.18f),
                BorderColor = PayrollControls.AccentColor.WithAlpha(0.55f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 8,
                ContentMarginRightOverride = 8,
                ContentMarginTopOverride = 2,
                ContentMarginBottomOverride = 2,
            },
        };
        _bankBadgeLabel = new Label
        {
            Name = "BankBadge",
            StyleClasses = { "LabelBig" },
            VerticalAlignment = VAlignment.Center,
            Modulate = Color.FromHex("#d7cff0"),
        };
        _bankBadge.AddChild(_bankBadgeLabel);
        header.AddChild(_bankBadge);
        var refresh = new Button
        {
            Text = Loc.GetString("payroll-refresh"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(112, 32),
            VerticalAlignment = VAlignment.Center,
        };
        refresh.OnPressed += _ => OnRefresh();
        header.AddChild(refresh);
        AddChild(header);

        _message = new RichTextLabel { HorizontalExpand = true };
        AddChild(_message);

        // Summary card: balance and earned this shift side by side.
        var summaryCard = PayrollControls.Card(14f);
        summaryCard.VerticalExpand = true;
        var summaryColumn = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        summaryColumn.AddChild(new Control { VerticalExpand = true });
        var summaryRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 0,
        };
        summaryColumn.AddChild(summaryRow);
        summaryColumn.AddChild(new Control { VerticalExpand = true });
        summaryCard.AddChild(summaryColumn);
        AddChild(summaryCard);

        var balanceBody = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        balanceBody.AddChild(new Label
        {
            Text = Loc.GetString("payroll-balance-title"),
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.SubtitleColor,
        });
        var balanceRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        _balanceValue = new Label
        {
            Name = "BalanceValue",
            Text = "?",
            StyleClasses = { "LabelHeadingBigger" },
            FontColorOverride = Color.White,
            VerticalAlignment = VAlignment.Center,
        };
        _balanceIconHost = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            VerticalAlignment = VAlignment.Center,
        };
        balanceRow.AddChild(_balanceValue);
        balanceRow.AddChild(_balanceIconHost);
        balanceBody.AddChild(balanceRow);
        summaryRow.AddChild(balanceBody);
        summaryRow.AddChild(PayrollControls.VerticalDivider());

        var salaryBody = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        salaryBody.AddChild(new Label
        {
            Text = Loc.GetString("payroll-salary"),
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.SubtitleColor,
        });
        var salaryRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        _salaryValue = new Label
        {
            Name = "SalaryValue",
            Text = "?",
            StyleClasses = { "LabelHeadingBigger" },
            FontColorOverride = Color.White,
            VerticalAlignment = VAlignment.Center,
        };
        salaryRow.AddChild(_salaryValue);
        _salaryIconHost = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            VerticalAlignment = VAlignment.Center,
        };
        salaryRow.AddChild(_salaryIconHost);
        salaryBody.AddChild(salaryRow);
        _shiftRateValue = new Label
        {
            Name = "ShiftRateValue",
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.SubtitleColor,
            VerticalAlignment = VAlignment.Center,
            Visible = false,
        };
        salaryBody.AddChild(_shiftRateValue);
        summaryRow.AddChild(salaryBody);

        // Actions card: withdraw and deposit side by side for station roles.
        var actionsCard = PayrollControls.Card(14f);
        actionsCard.VerticalExpand = true;
        var actionsColumn = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        actionsColumn.AddChild(new Control { VerticalExpand = true });
        _actionsBody = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
        };
        actionsColumn.AddChild(_actionsBody);
        actionsColumn.AddChild(new Control { VerticalExpand = true });
        actionsCard.AddChild(actionsColumn);
        AddChild(actionsCard);

        // Station actions: credits only.
        _creditsActions = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 0,
        };
        var withdrawColumn = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };
        withdrawColumn.AddChild(new Label
        {
            Text = Loc.GetString("payroll-withdraw-credits"),
            StyleClasses = { "LabelBig" },
            VerticalAlignment = VAlignment.Center,
        });
        var withdrawRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        _creditsInput = CreateAmountInput(1, PayrollExchange.MaxCreditsWithdraw, 100);
        _creditsInput.HorizontalExpand = true;
        withdrawRow.AddChild(_creditsInput);
        _withdrawCredits = new Button
        {
            Name = "WithdrawCreditsButton",
            Text = Loc.GetString("payroll-withdraw"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(96, 32),
            VerticalAlignment = VAlignment.Center,
        };
        _withdrawCredits.OnPressed += _ => OnWithdrawCredits();
        withdrawRow.AddChild(_withdrawCredits);
        withdrawColumn.AddChild(withdrawRow);
        _creditsActions.AddChild(withdrawColumn);
        _creditsActions.AddChild(PayrollControls.VerticalDivider());

        var depositColumn = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };
        depositColumn.AddChild(new Label
        {
            Text = Loc.GetString("payroll-deposit-credits"),
            StyleClasses = { "LabelBig" },
            VerticalAlignment = VAlignment.Center,
        });
        _depositCredits = new Button
        {
            Name = "DepositCreditsButton",
            Text = Loc.GetString("payroll-deposit"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(112, 32),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        _depositCredits.OnPressed += _ => OnDepositCredits();
        depositColumn.AddChild(_depositCredits);
        _creditsActions.AddChild(depositColumn);

        // Taipan actions: withdraw TC and top up TC with coins.
        _taipanActions = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };
        _bankCoinsLabel = new Label
        {
            Name = "BankCoins",
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        };
        _taipanActions.AddChild(_bankCoinsLabel);

        _telecrystalActions = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        _telecrystalActions.AddChild(new Label
        {
            Text = Loc.GetString("payroll-withdraw-telecrystals"),
            StyleClasses = { "LabelBig" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _telecrystalInput = CreateAmountInput(1, PayrollExchange.MaxTelecrystalsPerShift, 1);
        _telecrystalInput.MinSize = new Vector2(140, 32);
        _telecrystalActions.AddChild(_telecrystalInput);
        _withdrawTelecrystals = new Button
        {
            Name = "WithdrawTelecrystalsButton",
            Text = Loc.GetString("payroll-withdraw-tc"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(104, 32),
            VerticalAlignment = VAlignment.Center,
        };
        _withdrawTelecrystals.OnPressed += _ => OnWithdrawTelecrystals();
        _telecrystalActions.AddChild(_withdrawTelecrystals);
        _taipanActions.AddChild(_telecrystalActions);

        var depositTcRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        depositTcRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-deposit-telecrystals"),
            StyleClasses = { "LabelBig" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _depositTelecrystals = new Button
        {
            Name = "DepositTelecrystalsButton",
            Text = Loc.GetString("payroll-deposit-tc"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(140, 32),
            VerticalAlignment = VAlignment.Center,
        };
        _depositTelecrystals.OnPressed += _ => OnDepositTelecrystals();
        depositTcRow.AddChild(_depositTelecrystals);
        _taipanActions.AddChild(depositTcRow);

        var topUpRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        topUpRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-bank-topup-tc"),
            StyleClasses = { "LabelBig" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _topUpTelecrystalInput = CreateAmountInput(1, PayrollExchange.MaxTelecrystals, 1);
        _topUpTelecrystalInput.Name = "TopUpTelecrystalsInput";
        _topUpTelecrystalInput.MinSize = new Vector2(110, 32);
        topUpRow.AddChild(_topUpTelecrystalInput);
        _topUpTelecrystals = new Button
        {
            Name = "TopUpTelecrystalsButton",
            Text = Loc.GetString("payroll-exchange-buy"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(140, 32),
            VerticalAlignment = VAlignment.Center,
        };
        _topUpTelecrystals.OnPressed += _ => OnTopUpTelecrystals();
        topUpRow.AddChild(_topUpTelecrystals);
        _taipanActions.AddChild(topUpRow);
        _topUpTelecrystalInput.ValueChanged += _ => UpdateTopUpTelecrystalPrice();
        _topUpTelecrystalInput.LineEditControl.OnTextChanged += _ => UpdateTopUpTelecrystalPrice();
        UpdateTopUpTelecrystalPrice();

        SetLoading();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _system.Detach(this);
        base.Dispose(disposing);
    }

    public void ApplyState(PayrollStateEvent state)
    {
        if (state.View != PayrollAction.Bank)
            return;

        // Credits < 0 means the server rejected the request: wipe everything on screen, keep Refresh.
        if (state.Credits < 0)
        {
            ResetData();
            ShowMessage(string.IsNullOrEmpty(state.Message)
                ? Loc.GetString("payroll-unavailable")
                : state.Message);
            return;
        }

        _hasData = true;
        _isTaipan = state.IsTaipan;
        _tcRemaining = Math.Max(0, state.TcRemaining);

        _bankBadgeLabel.Text = _isTaipan
            ? Loc.GetString("payroll-bank-taipan-badge")
            : Loc.GetString("payroll-bank-station-badge");
        _bankBadge.Visible = true;

        _balanceIconHost.RemoveAllChildren();
        _balanceIconHost.AddChild(_isTaipan ? _telecrystalBalanceIcon : _creditBalanceIcon);
        _balanceValue.Text = (_isTaipan ? state.Telecrystals : state.Credits).ToString();
        _bankCoinsLabel.Visible = _isTaipan;
        _bankCoinsLabel.Text = _isTaipan
            ? Loc.GetString("payroll-bank-coins", ("coins", state.Coins))
            : string.Empty;

        _salaryValue.Text = state.Salary.ToString();
        _salaryIconHost.RemoveAllChildren();
        _salaryIconHost.AddChild(_isTaipan ? _telecrystalSalaryIcon : _creditSalaryIcon);

        _shiftRateValue.Visible = !_isTaipan && state.ShiftRate != 100;
        _shiftRateValue.Text = _shiftRateValue.Visible
            ? Loc.GetString("payroll-bank-shift-rate", ("rate", state.ShiftRate))
            : string.Empty;

        _actionsBody.RemoveAllChildren();
        _actionsBody.AddChild(_isTaipan ? _taipanActions : _creditsActions);
        UpdateActions();
        UpdateTopUpTelecrystalPrice();

        if (string.IsNullOrEmpty(state.Message))
            HideMessage();
        else
            ShowMessage(state.Message);
    }

    public void Clear()
    {
        ResetData();
        HideMessage();
    }

    private void OnRefresh()
    {
        if (!_hasData)
            SetLoading();
        _system.RequestRefresh(Pda, PayrollAction.Bank);
    }

    private void OnWithdrawCredits()
    {
        if (!_hasData || _isTaipan)
            return;

        if (!TryReadAmount(_creditsInput, 1, PayrollExchange.MaxCreditsWithdraw, out var amount))
        {
            ShowMessage(Loc.GetString("payroll-amount-invalid", ("max", PayrollExchange.MaxCreditsWithdraw)));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.WithdrawCredits, value: amount);
    }

    private void OnWithdrawTelecrystals()
    {
        if (!_hasData || !_isTaipan)
            return;

        if (!TryReadAmount(_telecrystalInput, 1, PayrollExchange.MaxTelecrystalsPerShift, out var amount))
        {
            ShowMessage(Loc.GetString("payroll-tc-amount-invalid", ("max", PayrollExchange.MaxTelecrystalsPerShift)));
            return;
        }

        if (amount > _tcRemaining)
        {
            ShowMessage(Loc.GetString("payroll-tc-limit",
                ("remaining", _tcRemaining), ("max", PayrollExchange.MaxTelecrystalsPerShift)));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.WithdrawTelecrystals, value: amount);
    }

    private void OnDepositCredits()
    {
        if (!_hasData || _isTaipan)
            return;

        _system.RequestAction(Pda, PayrollAction.DepositCredits);
    }

    private void OnDepositTelecrystals()
    {
        if (!_hasData || !_isTaipan)
            return;

        _system.RequestAction(Pda, PayrollAction.DepositTelecrystals);
    }

    private void OnTopUpTelecrystals()
    {
        if (!_hasData || !_isTaipan)
            return;

        if (!int.TryParse(_topUpTelecrystalInput.LineEditControl.Text, out var amount) ||
            !PayrollExchange.TryTelecrystalsCost(amount, out _))
        {
            ShowMessage(Loc.GetString("payroll-exchange-tc-invalid"));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.BankExchangeTelecrystals, value: amount);
    }

    private void UpdateTopUpTelecrystalPrice()
    {
        _topUpTelecrystals.Text = int.TryParse(_topUpTelecrystalInput.LineEditControl.Text, out var amount) &&
            PayrollExchange.TryTelecrystalsCost(amount, out var cost)
            ? Loc.GetString("payroll-exchange-price", ("cost", cost))
            : Loc.GetString("payroll-exchange-buy");
    }

    private void SetLoading()
    {
        ResetData();
        _message.Visible = true;
        _message.SetMarkupPermissive(Loc.GetString("payroll-loading"), PayrollControls.SubtitleColor);
    }

    private void ResetData()
    {
        _hasData = false;
        _isTaipan = false;
        _tcRemaining = 0;
        _bankBadge.Visible = false;
        _bankBadgeLabel.Text = string.Empty;
        _bankCoinsLabel.Visible = false;
        _bankCoinsLabel.Text = string.Empty;
        _balanceIconHost.RemoveAllChildren();
        _balanceValue.Text = "?";
        _salaryValue.Text = "?";
        _salaryIconHost.RemoveAllChildren();
        _shiftRateValue.Text = string.Empty;
        _shiftRateValue.Visible = false;
        _actionsBody.RemoveAllChildren();
        UpdateActions();
    }

    private void UpdateActions()
    {
        _withdrawCredits.Disabled = !_hasData || _isTaipan;
        _depositCredits.Disabled = !_hasData || _isTaipan;
        SetInputEnabled(_creditsInput, _hasData && !_isTaipan);

        var canWithdrawTc = _hasData && _isTaipan && _tcRemaining > 0;
        _withdrawTelecrystals.Disabled = !canWithdrawTc;
        SetInputEnabled(_telecrystalInput, canWithdrawTc);

        _depositTelecrystals.Disabled = !(_hasData && _isTaipan);

        var canTopUpTc = _hasData && _isTaipan;
        _topUpTelecrystals.Disabled = !canTopUpTc;
        SetInputEnabled(_topUpTelecrystalInput, canTopUpTc);
    }

    private void ShowMessage(string text)
    {
        _message.Visible = true;
        _message.SetMarkupPermissive(text, PayrollControls.MessageColor);
    }

    private void HideMessage()
    {
        _message.Visible = false;
        _message.SetMessage(string.Empty);
    }

    private static SpinBox CreateAmountInput(int min, int max, int initial)
    {
        var input = new SpinBox
        {
            MinSize = new Vector2(104, 32),
            IsValid = value => value >= min && value <= max,
        };
        var validAmount = input.LineEditControl.IsValid!;
        input.LineEditControl.IsValid = text => text.Length == 0 || validAmount(text);
        input.Value = initial;
        input.InitDefaultButtons();
        return input;
    }

    private static bool TryReadAmount(SpinBox input, int min, int max, out int amount)
    {
        return int.TryParse(input.LineEditControl.Text, out amount) && amount >= min && amount <= max;
    }

    private static void SetInputEnabled(SpinBox input, bool enabled)
    {
        input.LineEditDisabled = !enabled;
        input.SetButtonDisabled(!enabled);
    }
}
