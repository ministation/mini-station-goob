// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mini.Payroll;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

/// <summary>
/// Personal balances widget for the lobby shop: credits and telecrystals.
/// Requested only on open and by the Refresh button, never bound to shop state events.
/// </summary>
public sealed class PayrollBalancesWidget : PanelContainer, IPayrollView
{
    private static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    private static readonly Color MessageColor = Color.FromHex("#f0883e");
    private static readonly Color ValueColor = Color.FromHex("#c9d1d9");

    private readonly PayrollUiSystem _system;
    private readonly Label _credits;
    private readonly Label _telecrystals;
    private readonly RichTextLabel _message;
    private bool _active;
    private bool _hasData;

    public PayrollAction View => PayrollAction.Shop;
    public NetEntity Pda => NetEntity.Invalid;

    public PayrollBalancesWidget(PayrollUiSystem system)
    {
        _system = system;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#1a1622"),
            BorderColor = Color.FromHex("#8c7da8").WithAlpha(0.25f),
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 12,
            ContentMarginTopOverride = 8,
            ContentMarginBottomOverride = 8,
        };

        var root = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        AddChild(root);

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
            VerticalAlignment = VAlignment.Center,
        };
        root.AddChild(row);

        row.AddChild(new Label
        {
            Text = Loc.GetString("payroll-balances-header"),
            StyleClasses = { "LabelHeading" },
            VerticalAlignment = VAlignment.Center,
        });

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
        _credits = new Label
        {
            Text = "?",
            Modulate = ValueColor,
            VerticalAlignment = VAlignment.Center,
        };
        creditsRow.AddChild(_credits);
        creditsRow.AddChild(new CreditIcon { VerticalAlignment = VAlignment.Center });
        row.AddChild(creditsRow);

        var tcRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        tcRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-telecrystals"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _telecrystals = new Label
        {
            Text = "?",
            Modulate = ValueColor,
            VerticalAlignment = VAlignment.Center,
        };
        tcRow.AddChild(_telecrystals);
        row.AddChild(tcRow);

        row.AddChild(new Control { HorizontalExpand = true });

        var refresh = new Button
        {
            Text = Loc.GetString("payroll-refresh"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        refresh.OnPressed += _ => OnRefresh();
        row.AddChild(refresh);

        _message = new RichTextLabel { HorizontalExpand = true, Visible = false };
        root.AddChild(_message);

        Clear();
    }

    public void Activate()
    {
        if (_active)
            return;

        _active = true;
        if (!_hasData)
            ShowLoading();
        _system.Open(this);
    }

    public void Deactivate()
    {
        if (!_active)
            return;

        _active = false;
        _system.Detach(this);
    }

    public void ApplyState(PayrollStateEvent state)
    {
        if (state.View != PayrollAction.Shop)
            return;

        // Credits < 0 means the server rejected the request: wipe numbers, keep Refresh.
        if (state.Credits < 0)
        {
            _hasData = false;
            _credits.Text = "?";
            _telecrystals.Text = "?";
            ShowMessage(string.IsNullOrEmpty(state.Message)
                ? Loc.GetString("payroll-unavailable")
                : state.Message);
            return;
        }

        _hasData = true;
        _credits.Text = state.Credits.ToString();
        _telecrystals.Text = Loc.GetString("payroll-tc-amount", ("amount", state.Telecrystals));

        if (string.IsNullOrEmpty(state.Message))
            HideMessage();
        else
            ShowMessage(state.Message);
    }

    public void Clear()
    {
        _hasData = false;
        _credits.Text = "?";
        _telecrystals.Text = "?";
        HideMessage();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _active)
        {
            _active = false;
            _system.Detach(this);
        }
        base.Dispose(disposing);
    }

    private void OnRefresh()
    {
        if (!_active)
            return;

        if (!_hasData)
            ShowLoading();
        _system.RequestRefresh(Pda, PayrollAction.Shop);
    }

    private void ShowLoading()
    {
        _message.Visible = true;
        _message.SetMessage(Loc.GetString("payroll-loading"), SubtitleColor);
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
}
