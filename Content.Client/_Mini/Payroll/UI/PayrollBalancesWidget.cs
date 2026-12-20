// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.AntagTokens;
using Content.Client.Resources;
using Content.Shared._Mini.Payroll;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.IoC;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.Payroll.UI;

/// <summary>
/// Personal balances widget for the lobby shop: credits, telecrystals and coins.
/// Requested only on open and by the Refresh button, never bound to shop state events.
/// </summary>
public sealed class PayrollBalancesWidget : PanelContainer, IPayrollView
{
    private const string CoinIconPath = "/Textures/_Mini/Interface/Coin.png";

    private static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    private static readonly Color MessageColor = Color.FromHex("#f0883e");
    private static readonly Color ValueColor = Color.FromHex("#c9d1d9");

    private readonly PayrollUiSystem _system;
    private readonly AntagTokenUiSystem _tokens = IoCManager.Resolve<IEntityManager>().System<AntagTokenUiSystem>();
    private readonly Label _credits;
    private readonly Label _telecrystals;
    private readonly Label _coins;
    private readonly SpinBox _creditsInput;
    private readonly SpinBox _tcInput;
    private readonly Button _buyCredits;
    private readonly Button _buyTc;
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

        var coinsRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        coinsRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-coins"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _coins = new Label
        {
            Text = "?",
            Modulate = ValueColor,
            VerticalAlignment = VAlignment.Center,
        };
        coinsRow.AddChild(_coins);
        coinsRow.AddChild(new TextureRect
        {
            Texture = IoCManager.Resolve<IResourceCache>().GetTexture(CoinIconPath),
            SetWidth = 16,
            SetHeight = 16,
            MaxSize = new Vector2(16, 16),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = Control.MouseFilterMode.Pass,
        });
        row.AddChild(coinsRow);

        row.AddChild(new Control { HorizontalExpand = true });

        var refresh = new Button
        {
            Text = Loc.GetString("payroll-refresh"),
            MinSize = new Vector2(96, 28),
            VerticalAlignment = VAlignment.Center,
        };
        refresh.OnPressed += _ => OnRefresh();
        row.AddChild(refresh);

        var exchangeRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        exchangeRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-credits"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _creditsInput = CreateExchangeInput(PayrollExchange.MinCredits, PayrollExchange.MaxCredits, 1000, PayrollExchange.CreditsPerCoin);
        exchangeRow.AddChild(_creditsInput);
        _buyCredits = new Button
        {
            Text = Loc.GetString("payroll-exchange-buy"),
            MinSize = new Vector2(80, 28),
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString("payroll-exchange-credits-tooltip"),
        };
        _buyCredits.OnPressed += _ => OnBuyCredits();
        exchangeRow.AddChild(_buyCredits);

        exchangeRow.AddChild(new Control { MinSize = new Vector2(16, 0) });

        exchangeRow.AddChild(new Label
        {
            Text = Loc.GetString("payroll-exchange-tc"),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        });
        _tcInput = CreateExchangeInput(1, PayrollExchange.MaxTelecrystals, 1, 1);
        exchangeRow.AddChild(_tcInput);
        _buyTc = new Button
        {
            Text = Loc.GetString("payroll-exchange-buy"),
            MinSize = new Vector2(80, 28),
            VerticalAlignment = VAlignment.Center,
            ToolTip = Loc.GetString("payroll-exchange-tc-tooltip"),
        };
        _buyTc.OnPressed += _ => OnBuyTelecrystals();
        _creditsInput.ValueChanged += _ => UpdatePrices();
        _tcInput.ValueChanged += _ => UpdatePrices();
        _creditsInput.LineEditControl.OnTextChanged += _ => UpdatePrices();
        _tcInput.LineEditControl.OnTextChanged += _ => UpdatePrices();
        UpdatePrices();
        exchangeRow.AddChild(_buyTc);
        root.AddChild(exchangeRow);

        _message = new RichTextLabel { HorizontalExpand = true, Visible = false };
        root.AddChild(_message);

        Clear();
    }

    public void Activate()
    {
        if (_active)
            return;

        _active = true;
        _tokens.BalanceChanged += OnBalanceChanged;
        if (!_hasData)
            ShowLoading();
        _system.Open(this);
    }

    public void Deactivate()
    {
        if (!_active)
            return;

        _active = false;
        _tokens.BalanceChanged -= OnBalanceChanged;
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
            _coins.Text = "?";
            UpdateExchangeEnabled();
            ShowMessage(string.IsNullOrEmpty(state.Message)
                ? Loc.GetString("payroll-unavailable")
                : state.Message);
            return;
        }

        _hasData = true;
        _credits.Text = state.Credits.ToString();
        _telecrystals.Text = Loc.GetString("payroll-tc-amount", ("amount", state.Telecrystals));
        _coins.Text = state.Coins.ToString();
        UpdateExchangeEnabled();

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
        _coins.Text = "?";
        UpdateExchangeEnabled();
        HideMessage();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Deactivate();
        base.Dispose(disposing);
    }

    private void OnBalanceChanged(int coins)
    {
        if (_hasData)
            _coins.Text = coins.ToString();
    }

    private void UpdatePrices()
    {
        _buyCredits.Text = int.TryParse(_creditsInput.LineEditControl.Text, out var credits) &&
            PayrollExchange.TryCreditsCost(credits, out var cost)
            ? Loc.GetString("payroll-exchange-price", ("cost", cost))
            : Loc.GetString("payroll-exchange-buy");
        _buyTc.Text = int.TryParse(_tcInput.LineEditControl.Text, out var tc) &&
            PayrollExchange.TryTelecrystalsCost(tc, out cost)
            ? Loc.GetString("payroll-exchange-price", ("cost", cost))
            : Loc.GetString("payroll-exchange-buy");
    }

    private void OnRefresh()
    {
        if (!_active)
            return;

        if (!_hasData)
            ShowLoading();
        _system.RequestRefresh(Pda, PayrollAction.Shop);
    }

    private void OnBuyCredits()
    {
        if (!_active || !_hasData)
            return;

        if (!int.TryParse(_creditsInput.LineEditControl.Text, out var credits) ||
            !PayrollExchange.TryCreditsCost(credits, out _))
        {
            ShowMessage(Loc.GetString("payroll-exchange-credits-invalid"));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.ExchangeCredits, value: credits);
    }

    private void OnBuyTelecrystals()
    {
        if (!_active || !_hasData)
            return;

        if (!int.TryParse(_tcInput.LineEditControl.Text, out var telecrystals) ||
            !PayrollExchange.TryTelecrystalsCost(telecrystals, out _))
        {
            ShowMessage(Loc.GetString("payroll-exchange-tc-invalid"));
            return;
        }

        _system.RequestAction(Pda, PayrollAction.ExchangeTelecrystals, value: telecrystals);
    }

    private void UpdateExchangeEnabled()
    {
        _creditsInput.LineEditDisabled = !_hasData;
        _creditsInput.SetButtonDisabled(!_hasData);
        _tcInput.LineEditDisabled = !_hasData;
        _tcInput.SetButtonDisabled(!_hasData);
        _buyCredits.Disabled = !_hasData;
        _buyTc.Disabled = !_hasData;
    }

    private static SpinBox CreateExchangeInput(int min, int max, int initial, int step)
    {
        var input = new SpinBox
        {
            MinSize = new Vector2(120, 28),
            IsValid = value => value >= min && value <= max,
            VerticalAlignment = VAlignment.Center,
        };
        // Accept partial numbers while typing; the range is enforced by the buttons and validated on Buy.
        input.LineEditControl.IsValid = str => str.Length == 0 || int.TryParse(str, out _);
        input.Value = initial;
        input.AddLeftButton(-step, "-");
        input.AddRightButton(step, "+");
        return input;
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
