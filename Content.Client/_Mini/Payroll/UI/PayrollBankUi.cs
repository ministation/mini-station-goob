// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Client.UserInterface.Fragments;
using Content.Shared._Mini.Payroll;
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
    private static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    private static readonly Color MessageColor = Color.FromHex("#f0883e");
    private static readonly Color ValueColor = Color.FromHex("#c9d1d9");

    private readonly PayrollUiSystem _system;
    private readonly Label _creditsValue;
    private readonly BoxContainer _telecrystalsRow;
    private readonly Label _telecrystalsValue;
    private readonly BoxContainer _salaryAmount;
    private readonly BoxContainer _rateRow;
    private readonly RichTextLabel _message;
    private readonly SpinBox _creditsInput;
    private readonly Button _withdrawCredits;
    private readonly Button _depositCredits;
    private readonly BoxContainer _telecrystalsWithdraw;
    private readonly SpinBox _telecrystalsInput;
    private readonly Button _withdrawTelecrystals;

    private bool _hasData;
    private bool _isTaipan;
    private bool _showTelecrystals;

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

        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        header.AddChild(new Label
        {
            Text = Loc.GetString("payroll-bank-header"),
            StyleClasses = { "LabelHeading" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        var refresh = new Button
        {
            Text = Loc.GetString("payroll-refresh"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        refresh.OnPressed += _ => OnRefresh();
        header.AddChild(refresh);
        AddChild(header);

        _message = new RichTextLabel { HorizontalExpand = true };
        AddChild(_message);

        var creditsRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        creditsRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-credits"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _creditsValue = new Label
        {
            Text = "?",
            Modulate = ValueColor,
            VerticalAlignment = VAlignment.Center,
        };
        creditsRow.AddChild(_creditsValue);
        creditsRow.AddChild(new CreditIcon { VerticalAlignment = VAlignment.Center });
        AddChild(creditsRow);

        _telecrystalsRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
            Visible = false,
        };
        _telecrystalsRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-telecrystals"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _telecrystalsValue = new Label
        {
            Text = "?",
            Modulate = ValueColor,
            VerticalAlignment = VAlignment.Center,
        };
        _telecrystalsRow.AddChild(_telecrystalsValue);
        AddChild(_telecrystalsRow);

        var salaryRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        salaryRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-salary"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _salaryAmount = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 4,
            VerticalAlignment = VAlignment.Center,
        };
        salaryRow.AddChild(_salaryAmount);
        AddChild(salaryRow);
        _rateRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        AddChild(_rateRow);
        var help = new RichTextLabel { HorizontalExpand = true };
        help.SetMessage(Loc.GetString("payroll-bank-help"), SubtitleColor);
        AddChild(help);

        AddChild(PayrollControls.Divider());

        var withdrawRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        withdrawRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-withdraw-credits"),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _creditsInput = CreateAmountInput(1, 1000, 100);
        withdrawRow.AddChild(_creditsInput);
        _withdrawCredits = new Button
        {
            Text = Loc.GetString("payroll-withdraw"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        _withdrawCredits.OnPressed += _ => OnWithdrawCredits();
        withdrawRow.AddChild(_withdrawCredits);
        AddChild(withdrawRow);

        var depositRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        depositRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-deposit-credits"),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _depositCredits = new Button
        {
            Text = Loc.GetString("payroll-deposit"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        _depositCredits.OnPressed += _ => OnDepositCredits();
        depositRow.AddChild(_depositCredits);
        AddChild(depositRow);

        _telecrystalsWithdraw = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            Visible = false,
        };
        var withdrawTcRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        withdrawTcRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-withdraw-telecrystals"),
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _telecrystalsInput = CreateAmountInput(1, 5, 1);
        withdrawTcRow.AddChild(_telecrystalsInput);
        _withdrawTelecrystals = new Button
        {
            Text = Loc.GetString("payroll-withdraw-tc"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        _withdrawTelecrystals.OnPressed += _ => OnWithdrawTelecrystals();
        withdrawTcRow.AddChild(_withdrawTelecrystals);
        _telecrystalsWithdraw.AddChild(withdrawTcRow);
        AddChild(_telecrystalsWithdraw);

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
            _hasData = false;
            _isTaipan = false;
            _showTelecrystals = false;
            UpdateData();
            ShowMessage(string.IsNullOrEmpty(state.Message)
                ? Loc.GetString("payroll-unavailable")
                : state.Message);
            return;
        }

        _hasData = true;
        _isTaipan = state.IsTaipan;
        _showTelecrystals = state.IsTaipan || state.Telecrystals > 0;
        _creditsValue.Text = state.Credits.ToString();
        _telecrystalsValue.Text = Loc.GetString("payroll-tc-amount", ("amount", state.Telecrystals));
        _salaryAmount.RemoveAllChildren();
        if (_isTaipan)
            _salaryAmount.AddChild(PayrollControls.TcAmount(state.Salary));
        else
            _salaryAmount.AddChild(PayrollControls.CreditAmount(state.Salary));
        _rateRow.RemoveAllChildren();
        if (_isTaipan)
            _rateRow.AddChild(new Label
            {
                Text = Loc.GetString("payroll-tc-rate"),
                Modulate = SubtitleColor,
                VerticalAlignment = VAlignment.Center,
            });
        else
        {
            _rateRow.AddChild(new Label
            {
                Text = Loc.GetString("payroll-rate-label"),
                Modulate = SubtitleColor,
                VerticalAlignment = VAlignment.Center,
            });
            _rateRow.AddChild(PayrollControls.CreditAmount(state.HourlyRate));
            _rateRow.AddChild(new Label
            {
                Text = Loc.GetString("payroll-rate-per-hour"),
                Modulate = SubtitleColor,
                VerticalAlignment = VAlignment.Center,
            });
        }

        UpdateData();

        if (string.IsNullOrEmpty(state.Message))
            HideMessage();
        else
            ShowMessage(state.Message);
    }

    public void Clear()
    {
        _hasData = false;
        _isTaipan = false;
        _showTelecrystals = false;
        UpdateData();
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
        if (!_hasData)
            return;

        if (!TryReadAmount(_creditsInput, 1, 1000, out var amount))
        {
            ShowMessage(Loc.GetString("payroll-amount-invalid"));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.WithdrawCredits, value: amount);
    }

    private void OnWithdrawTelecrystals()
    {
        if (!_hasData || !_showTelecrystals)
            return;

        if (!TryReadAmount(_telecrystalsInput, 1, 5, out var amount))
        {
            ShowMessage(Loc.GetString("payroll-tc-amount-invalid"));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.WithdrawTelecrystals, value: amount);
    }

    private void OnDepositCredits()
    {
        if (!_hasData)
            return;

        _system.RequestAction(Pda, PayrollAction.DepositCredits);
    }

    private void SetLoading()
    {
        _hasData = false;
        _isTaipan = false;
        _showTelecrystals = false;
        UpdateData();
        _message.Visible = true;
        _message.SetMessage(Loc.GetString("payroll-loading"), SubtitleColor);
    }

    private void UpdateData()
    {
        if (!_hasData)
        {
            _creditsValue.Text = "?";
            _telecrystalsValue.Text = "?";
            _salaryAmount.RemoveAllChildren();
            _rateRow.RemoveAllChildren();
            _salaryAmount.AddChild(new Label
            {
                Text = "?",
                Modulate = ValueColor,
                VerticalAlignment = VAlignment.Center,
            });
        }

        _rateRow.Visible = _hasData;
        _telecrystalsRow.Visible = _hasData && _showTelecrystals;
        _telecrystalsWithdraw.Visible = _hasData && _showTelecrystals;
        _withdrawCredits.Disabled = !_hasData;
        _depositCredits.Disabled = !_hasData;
        _withdrawTelecrystals.Disabled = !_hasData || !_showTelecrystals;
        SetInputEnabled(_creditsInput, _hasData);
        SetInputEnabled(_telecrystalsInput, _hasData && _showTelecrystals);
    }

    private void ShowMessage(string text)
    {
        _message.Visible = true;
        _message.SetMessage(text, MessageColor);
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
            MinSize = new Vector2(120, 28),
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
