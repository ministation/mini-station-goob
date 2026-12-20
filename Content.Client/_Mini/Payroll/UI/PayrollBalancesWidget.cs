// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.AntagTokens;
using Content.Client._Mini.Payroll;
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
/// Bank tab of the lobby shop: account balances, coin exchange and refresh.
/// Requested only on open and by the Refresh button, never bound to shop state events.
/// </summary>
public sealed class PayrollBalancesWidget : PanelContainer, IPayrollView
{
    private const string CoinIconPath = "/Textures/_Mini/Interface/Coin.png";
    private static readonly Color PageBackgroundColor = Color.FromHex("#0e0c14");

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
        HorizontalExpand = true;
        VerticalExpand = true;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = PageBackgroundColor,
            ContentMarginLeftOverride = 16,
            ContentMarginRightOverride = 16,
            ContentMarginTopOverride = 12,
            ContentMarginBottomOverride = 12,
        };

        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        AddChild(scroll);

        var root = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 10,
        };
        scroll.AddChild(root);

        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
            VerticalAlignment = VAlignment.Center,
        };
        root.AddChild(header);
        header.AddChild(new Label
        {
            Text = Loc.GetString("payroll-balances-header"),
            StyleClasses = { "LabelBig" },
            VerticalAlignment = VAlignment.Center,
        });
        header.AddChild(new Label
        {
            Text = Loc.GetString("payroll-balances-note"),
            Modulate = PayrollControls.SubtitleColor,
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

        _message = new RichTextLabel { HorizontalExpand = true };
        root.AddChild(_message);

        var balancesRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 10,
        };
        root.AddChild(balancesRow);

        var creditsCard = CreateBalanceCard(Loc.GetString("payroll-credits"),
            new CreditIcon(PayrollControls.CurrencyIconSize));
        _credits = creditsCard.Value;
        _credits.Name = "CreditsBalance";
        balancesRow.AddChild(creditsCard.Card);

        var telecrystalsCard = CreateBalanceCard(Loc.GetString("payroll-telecrystals"),
            new TelecrystalIcon(PayrollControls.CurrencyIconSize));
        _telecrystals = telecrystalsCard.Value;
        _telecrystals.Name = "TelecrystalsBalance";
        balancesRow.AddChild(telecrystalsCard.Card);

        var coinsCard = CreateBalanceCard(Loc.GetString("payroll-coins"), new TextureRect
        {
            Texture = IoCManager.Resolve<IResourceCache>().GetTexture(CoinIconPath),
            SetWidth = PayrollControls.CurrencyIconSize,
            SetHeight = PayrollControls.CurrencyIconSize,
            MaxSize = new Vector2(PayrollControls.CurrencyIconSize, PayrollControls.CurrencyIconSize),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Pass,
        });
        _coins = coinsCard.Value;
        _coins.Name = "CoinsBalance";
        balancesRow.AddChild(coinsCard.Card);

        var exchangeRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 10,
        };
        root.AddChild(exchangeRow);

        var creditsExchange = CreateExchangeBlock(
            Loc.GetString("payroll-exchange-credits-title"),
            Loc.GetString("payroll-exchange-credits-rate"),
            Loc.GetString("payroll-exchange-credits-tooltip"),
            PayrollExchange.MinCredits, PayrollExchange.MaxCredits, 1000, PayrollExchange.CreditsPerCoin);
        _creditsInput = creditsExchange.Input;
        _creditsInput.Name = "ExchangeCreditsInput";
        _buyCredits = creditsExchange.Buy;
        _buyCredits.Name = "ExchangeCreditsButton";
        _buyCredits.OnPressed += _ => OnBuyCredits();
        exchangeRow.AddChild(creditsExchange.Card);

        var telecrystalsExchange = CreateExchangeBlock(
            Loc.GetString("payroll-exchange-tc-title"),
            Loc.GetString("payroll-exchange-tc-rate"),
            Loc.GetString("payroll-exchange-tc-tooltip"),
            1, PayrollExchange.MaxTelecrystals, 1, 1);
        _tcInput = telecrystalsExchange.Input;
        _tcInput.Name = "ExchangeTcInput";
        _buyTc = telecrystalsExchange.Buy;
        _buyTc.Name = "ExchangeTcButton";
        _buyTc.OnPressed += _ => OnBuyTelecrystals();
        exchangeRow.AddChild(telecrystalsExchange.Card);

        _creditsInput.ValueChanged += _ => UpdatePrices();
        _tcInput.ValueChanged += _ => UpdatePrices();
        _creditsInput.LineEditControl.OnTextChanged += _ => UpdatePrices();
        _tcInput.LineEditControl.OnTextChanged += _ => UpdatePrices();
        UpdatePrices();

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
        _telecrystals.Text = state.Telecrystals.ToString();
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

    private static (PanelContainer Card, Label Value) CreateBalanceCard(string title, Control icon)
    {
        var card = PayrollControls.Card(12f);
        var body = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        card.AddChild(body);
        body.AddChild(new Label
        {
            Text = title,
            Modulate = PayrollControls.SubtitleColor,
        });
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        var value = new Label
        {
            Text = "?",
            StyleClasses = { "LabelBig" },
            Modulate = Color.White,
            VerticalAlignment = VAlignment.Center,
        };
        row.AddChild(value);
        row.AddChild(icon);
        body.AddChild(row);
        return (card, value);
    }

    private static (PanelContainer Card, SpinBox Input, Button Buy) CreateExchangeBlock(
        string title, string rate, string tooltip, int min, int max, int initial, int step)
    {
        var card = PayrollControls.Card(12f);
        var body = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 4,
        };
        card.AddChild(body);
        body.AddChild(new Label
        {
            Text = title,
            StyleClasses = { "LabelHeading" },
        });
        body.AddChild(new Label
        {
            Text = rate,
            Modulate = PayrollControls.SubtitleColor,
        });
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 8,
            VerticalAlignment = VAlignment.Center,
        };
        var input = CreateExchangeInput(min, max, initial, step);
        row.AddChild(input);
        var buy = new Button
        {
            Text = Loc.GetString("payroll-exchange-buy"),
            MinSize = new Vector2(160, 28),
            VerticalAlignment = VAlignment.Center,
            ToolTip = tooltip,
        };
        row.AddChild(buy);
        body.AddChild(row);
        return (card, input, buy);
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
        _message.SetMessage(Loc.GetString("payroll-loading"), PayrollControls.SubtitleColor);
    }

    private void ShowMessage(string text)
    {
        _message.Visible = true;
        _message.SetMessage(text, PayrollControls.MessageColor);
    }

    private void HideMessage()
    {
        _message.Visible = false;
        _message.SetMessage(string.Empty);
    }
}
