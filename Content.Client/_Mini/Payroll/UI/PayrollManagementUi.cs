// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Client.Message;
using Content.Client.UserInterface.Fragments;
using Content.Shared.StatusIcon;
using Content.Shared._Mini.Payroll;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

/// <summary>
/// Central Command payroll management cartridge UI (operator and chief of staff).
/// Employee data and revision are delivered only by the private PayrollStateEvent.
/// </summary>
public sealed partial class PayrollManagementUi : UIFragment
{
    private PayrollManagementView? _view;

    public override Control GetUIFragmentRoot() => _view!;

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _view?.Dispose();
        var entMan = IoCManager.Resolve<IEntityManager>();
        var system = entMan.System<PayrollUiSystem>();
        var pda = entMan.GetNetEntity(userInterface.Owner);
        var view = new PayrollManagementView(system, pda);
        _view = view;
        system.Open(view);
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        // Account data never travels through shared BUI state.
    }
}

public sealed class PayrollManagementView : BoxContainer, IPayrollView
{
    private static readonly int[] RateOptions = [50, 75, 100, 125, 150];
    private static readonly int[] ShiftRateOptions = [50, 75, 100];

    private readonly PayrollUiSystem _system;
    private readonly IPrototypeManager _prototypes;
    private readonly SpriteSystem _sprites;
    private readonly Label _shiftRateValue;
    private readonly List<(int Rate, Button Button)> _shiftButtons = new();
    private readonly RichTextLabel _message;
    private readonly BoxContainer _employees;
    private readonly Label _employeesHeader;
    private readonly PanelContainer _confirmPanel;
    private readonly RichTextLabel _confirmLabel;

    private bool _hasData;
    private int _shiftRate;
    private int _revision = -1;
    private ConfirmKind _confirmKind = ConfirmKind.None;
    private int _confirmTarget;
    private int _confirmValue;

    public PayrollAction View => PayrollAction.Management;
    public NetEntity Pda { get; }

    public PayrollManagementView(PayrollUiSystem system, NetEntity pda)
    {
        _system = system;
        Pda = pda;
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _sprites = IoCManager.Resolve<IEntityManager>().System<SpriteSystem>();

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
            Text = Loc.GetString("payroll-management-header"),
            StyleClasses = { "LabelHeading" },
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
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

        _confirmPanel = new PanelContainer
        {
            Name = "ConfirmPanel",
            Visible = false,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#2a2118"),
                BorderColor = PayrollControls.MessageColor,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 10,
                ContentMarginRightOverride = 10,
                ContentMarginTopOverride = 8,
                ContentMarginBottomOverride = 8,
            },
        };
        var confirmation = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        confirmation.AddChild(new Label
        {
            Text = Loc.GetString("payroll-confirm-title"),
            StyleClasses = { "LabelHeading" },
        });
        _confirmLabel = new RichTextLabel
        {
            Name = "ConfirmLabel",
            HorizontalExpand = true,
        };
        confirmation.AddChild(_confirmLabel);
        var confirmRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalAlignment = HAlignment.Right,
        };
        var confirm = new Button
        {
            Name = "ConfirmButton",
            Text = Loc.GetString("payroll-confirm"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(120, 32),
            VerticalAlignment = VAlignment.Center,
        };
        confirm.OnPressed += _ => OnConfirm();
        confirmRow.AddChild(confirm);
        var cancel = new Button
        {
            Name = "CancelButton",
            Text = Loc.GetString("payroll-cancel"),
            StyleClasses = { "ButtonBig" },
            MinSize = new Vector2(96, 32),
            VerticalAlignment = VAlignment.Center,
        };
        cancel.OnPressed += _ => HideConfirm();
        confirmRow.AddChild(cancel);
        confirmation.AddChild(confirmRow);
        _confirmPanel.AddChild(confirmation);
        AddChild(_confirmPanel);

        var shiftCard = PayrollControls.Card();
        var shiftRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        shiftCard.AddChild(shiftRow);
        shiftRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-shift-rate"),
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.SubtitleColor,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        });
        _shiftRateValue = new Label
        {
            Text = "?",
            StyleClasses = { "LabelBig" },
            Modulate = PayrollControls.ValueColor,
            MinWidth = 52,
            VerticalAlignment = VAlignment.Center,
        };
        shiftRow.AddChild(_shiftRateValue);
        foreach (var rate in ShiftRateOptions)
        {
            var rateValue = rate;
            var button = new Button
            {
                Text = $"{rate}%",
                StyleClasses = { "ButtonBig" },
                MinSize = new Vector2(64, 32),
                VerticalAlignment = VAlignment.Center,
            };
            button.OnPressed += _ => OnShiftRatePressed(rateValue);
            _shiftButtons.Add((rate, button));
            shiftRow.AddChild(button);
        }
        AddChild(shiftCard);

        _employeesHeader = new Label
        {
            Text = Loc.GetString("payroll-employees"),
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, 4, 0, 0),
        };
        AddChild(_employeesHeader);

        var scroll = new ScrollContainer
        {
            VerticalExpand = true,
            HorizontalExpand = true,
            HScrollEnabled = false,
            VScrollEnabled = true,
        };
        _employees = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 6,
        };
        scroll.AddChild(_employees);
        AddChild(scroll);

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
        if (state.View != PayrollAction.Management)
            return;

        HideConfirm();

        // Credits < 0 means the server rejected the request: wipe numbers and list, keep Refresh.
        if (state.Credits < 0)
        {
            ResetData();
            ShowMessage(string.IsNullOrEmpty(state.Message)
                ? Loc.GetString("payroll-unavailable")
                : state.Message);
            return;
        }

        _hasData = true;
        _shiftRate = state.ShiftRate;
        _revision = state.Revision;
        _shiftRateValue.Text = $"{_shiftRate}%";
        UpdateShiftButtons();
        _employeesHeader.Text = Loc.GetString("payroll-employees-count", ("count", state.Employees.Count));
        RebuildEmployees(state.Employees);

        if (string.IsNullOrEmpty(state.Message))
            HideMessage();
        else
            ShowMessage(state.Message);
    }

    public void Clear()
    {
        HideConfirm();
        ResetData();
        HideMessage();
    }

    private void OnRefresh()
    {
        if (!_hasData)
            SetLoading();
        _system.RequestRefresh(Pda, PayrollAction.Management);
    }

    private void OnShiftRatePressed(int rate)
    {
        if (!_hasData || rate == _shiftRate)
            return;

        if (rate < _shiftRate)
        {
            AskConfirm(ConfirmKind.ShiftRate, 0, rate,
                Loc.GetString("payroll-confirm-shift", ("rate", rate)));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.SetShiftRate, value: rate, revision: _revision);
    }

    private void OnEmployeeRateSelected(PayrollEmployee employee, int rate)
    {
        if (!_hasData || employee.Dismissed || rate == employee.Rate)
            return;

        _system.RequestAction(Pda, PayrollAction.SetRate, employee.Id, rate, _revision);
    }

    private void AskDismiss(PayrollEmployee employee)
    {
        if (!_hasData || employee.Dismissed)
            return;

        AskConfirm(ConfirmKind.Dismiss, employee.Id, 0,
            Loc.GetString("payroll-confirm-dismiss", ("name", employee.Name)));
    }

    private void AskConfirm(ConfirmKind kind, int target, int value, string text)
    {
        _confirmKind = kind;
        _confirmTarget = target;
        _confirmValue = value;
        _confirmLabel.SetMessage(text);
        _confirmPanel.Visible = true;
    }

    private void HideConfirm()
    {
        _confirmKind = ConfirmKind.None;
        _confirmTarget = 0;
        _confirmValue = 0;
        _confirmPanel.Visible = false;
    }

    private void OnConfirm()
    {
        if (!_hasData || _confirmKind == ConfirmKind.None)
        {
            HideConfirm();
            return;
        }

        var kind = _confirmKind;
        var target = _confirmTarget;
        var value = _confirmValue;
        HideConfirm();

        if (kind == ConfirmKind.Dismiss)
            _system.RequestAction(Pda, PayrollAction.Dismiss, target, revision: _revision);
        else if (kind == ConfirmKind.ShiftRate)
            _system.RequestAction(Pda, PayrollAction.SetShiftRate, value: value, revision: _revision);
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
        _shiftRate = 0;
        _revision = -1;
        _shiftRateValue.Text = "?";
        _employeesHeader.Text = Loc.GetString("payroll-employees");
        _employees.RemoveAllChildren();
        UpdateShiftButtons();
    }

    private void UpdateShiftButtons()
    {
        foreach (var (rate, button) in _shiftButtons)
            button.Disabled = !_hasData || rate == _shiftRate;
    }

    private void RebuildEmployees(IReadOnlyList<PayrollEmployee> employees)
    {
        _employees.RemoveAllChildren();
        if (employees.Count == 0)
        {
            _employees.AddChild(new Label
            {
                Text = Loc.GetString("payroll-no-employees"),
                Modulate = PayrollControls.SubtitleColor,
                Margin = new Thickness(0, 4),
            });
            return;
        }

        foreach (var employee in employees)
            _employees.AddChild(BuildEmployeeRow(employee));
    }

    private Control BuildEmployeeRow(PayrollEmployee employee)
    {
        var card = PayrollControls.Card(6f);
        card.Modulate = employee.Dismissed ? Color.White.WithAlpha(0.55f) : Color.White;

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
        };
        card.AddChild(row);
        row.AddChild(BuildJobIcon(employee.JobIcon));

        var info = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = 2,
        };
        info.AddChild(new Label
        {
            Text = employee.Name,
            ToolTip = employee.Name,
            StyleClasses = { "LabelBig" },
            MouseFilter = MouseFilterMode.Pass,
            ClipText = true,
            HorizontalExpand = true,
        });
        var jobRate = Loc.GetString("payroll-job-rate", ("job", employee.Job), ("rate", FormatRate(employee)));
        var rateValue = new RichTextLabel
        {
            Name = "RateValue",
            MouseFilter = MouseFilterMode.Pass,
            HorizontalExpand = true,
        };
        rateValue.SetMarkupPermissive(jobRate, PayrollControls.SubtitleColor);
        CreditTooltip.Attach(rateValue, jobRate);
        info.AddChild(rateValue);
        row.AddChild(info);

        var rates = new OptionButton
        {
            Name = "RateSelect",
            MinSize = new Vector2(80, 32),
            VerticalAlignment = VAlignment.Center,
        };
        foreach (var rate in RateOptions)
            rates.AddItem($"{rate}%", rate);
        if (!RateOptions.Contains(employee.Rate))
            rates.AddItem($"{employee.Rate}%", employee.Rate);
        rates.TrySelectId(employee.Rate);
        rates.Disabled = employee.Dismissed;
        if (!employee.Dismissed)
            rates.OnItemSelected += args => OnEmployeeRateSelected(employee, args.Id);
        row.AddChild(rates);

        if (employee.Dismissed)
        {
            row.AddChild(new Label
            {
                Text = Loc.GetString("payroll-dismissed"),
                StyleClasses = { "LabelBig" },
                Modulate = PayrollControls.SubtitleColor,
                MinSize = new Vector2(104, 32),
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            });
        }
        else
        {
            var dismiss = new Button
            {
                Name = "DismissButton",
                Text = Loc.GetString("payroll-dismiss"),
                StyleClasses = { "ButtonBig" },
                MinSize = new Vector2(104, 32),
                VerticalAlignment = VAlignment.Center,
            };
            dismiss.OnPressed += _ => AskDismiss(employee);
            row.AddChild(dismiss);
        }

        return card;
    }

    private Control BuildJobIcon(string iconId)
    {
        Texture? texture = null;
        if (!string.IsNullOrWhiteSpace(iconId) &&
            _prototypes.TryIndex<JobIconPrototype>(iconId, out var jobIcon))
        {
            texture = _sprites.Frame0(jobIcon.Icon);
        }

        var size = new Vector2(PayrollControls.JobIconSize, PayrollControls.JobIconSize);
        if (texture == null)
            return new Control { MinSize = size, MaxSize = size };

        return new TextureRect
        {
            Name = "JobIcon",
            Texture = texture,
            MinSize = size,
            MaxSize = size,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
    }

    private string FormatRate(PayrollEmployee employee)
    {
        var finalRate = (int) ((long) employee.HourlyRate * employee.Rate * _shiftRate / 10000);
        return finalRate == employee.HourlyRate
            ? Loc.GetString("payroll-rate-hourly", ("rate", employee.HourlyRate))
            : Loc.GetString("payroll-rate-effective", ("base", employee.HourlyRate), ("final", finalRate));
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

    private enum ConfirmKind : byte
    {
        None,
        Dismiss,
        ShiftRate,
    }
}
