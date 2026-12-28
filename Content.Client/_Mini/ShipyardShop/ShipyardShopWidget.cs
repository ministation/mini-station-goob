// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Shared._Mini.ShipyardShop;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.ShipyardShop;

/// <summary>
///     Shipyard tab of the lobby shop: shows vessels kept in the player's hangar and lets them pay
///     personal credits to repair saved hull and component damage.
/// </summary>
public sealed class ShipyardShopWidget : PanelContainer
{
    private static readonly Color PageBackgroundColor = Color.FromHex("#0e0c14");
    private static readonly Color CardBackgroundColor = Color.FromHex("#1a1622").WithAlpha(0.95f);
    private static readonly Color CardBorderColor = Color.FromHex("#8c7da8").WithAlpha(0.3f);
    private static readonly Color SubtitleColor = Color.FromHex("#B4AFBF");
    private static readonly Color SuccessColor = Color.FromHex("#3fb950");
    private static readonly Color ErrorColor = Color.FromHex("#f0883e");

    private readonly ShipyardShopUiSystem _system;
    private readonly Label _creditsLabel;
    private readonly RichTextLabel _messageLabel;
    private readonly BoxContainer _vesselsBox;
    private readonly BoxContainer _upgradesBox;
    private readonly BoxContainer _marketBox;
    private readonly TabContainer _tabs;
    private readonly int _marketTab;
    private ShipMarketConfirmWindow? _confirmWindow;
    private bool _active;

    public ShipyardShopWidget(ShipyardShopUiSystem system)
    {
        _system = system;
        HorizontalExpand = true;
        VerticalExpand = true;
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = PageBackgroundColor,
            ContentMarginLeftOverride = 12,
            ContentMarginRightOverride = 12,
            ContentMarginTopOverride = 12,
            ContentMarginBottomOverride = 12,
        };

        var root = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 12,
        };
        AddChild(root);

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
            Text = Loc.GetString("shipyard-shop-title"),
            ClipText = true,
            HorizontalExpand = true,
            StyleClasses = { "LabelBig" },
            VerticalAlignment = VAlignment.Center,
        });

        _creditsLabel = new Label
        {
            Text = Loc.GetString("shipyard-shop-balance", ("amount", 0)),
            Modulate = SubtitleColor,
            VerticalAlignment = VAlignment.Center,
        };
        header.AddChild(_creditsLabel);

        var refresh = new Button
        {
            Text = Loc.GetString("shipyard-shop-refresh"),
            MinSize = new Vector2(96, 30),
            VerticalAlignment = VAlignment.Center,
        };
        refresh.OnPressed += _ =>
        {
            _system.RequestState();
            if (_active)
                _system.RequestMarket();
        };
        header.AddChild(refresh);

        _messageLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            Visible = false,
        };
        root.AddChild(_messageLabel);

        _tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true };
        root.AddChild(_tabs);
        _vesselsBox = AddPage(_tabs, "shipyard-repairs", "shipyard-shop-subtitle");
        _upgradesBox = AddPage(_tabs, "shipyard-upgrades", "shipyard-upgrade-hint");
        _marketBox = AddPage(_tabs, "ship-market-ui-tab", "ship-market-ui-hint");
        _marketTab = _tabs.ChildCount - 1;
        _tabs.OnTabChanged += tab =>
        {
            if (tab != _marketTab)
                return;
            if (_active)
                _system.RequestMarket();
            UpdateMarketView();
        };

        UpdateState(null);
    }

    private static BoxContainer AddPage(TabContainer tabs, string title, string hint)
    {
        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
        };
        tabs.AddChild(scroll);
        TabContainer.SetTabTitle(scroll, Loc.GetString(title));
        var content = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 12,
            Margin = new Thickness(6),
        };
        scroll.AddChild(content);
        content.AddChild(Description(hint));
        var list = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        content.AddChild(list);
        return list;
    }

    private static RichTextLabel Description(string key)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(Loc.GetString(key), SubtitleColor);
        return label;
    }

    public void Activate()
    {
        if (_active)
            return;

        _active = true;
        _system.StateChanged += OnStateChanged;
        _system.MarketChanged += OnMarketChanged;
        _system.RequestState();
        if (_tabs.CurrentTab == _marketTab)
            _system.RequestMarket();
        if (_system.State != null)
            UpdateState(_system.State);
        if (_tabs.CurrentTab == _marketTab && _system.MarketState != null)
            UpdateMarket(_system.MarketState);
    }

    public void Deactivate()
    {
        if (!_active)
            return;

        _active = false;
        _system.StateChanged -= OnStateChanged;
        _system.MarketChanged -= OnMarketChanged;
        _confirmWindow?.Close();
        _confirmWindow = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            Deactivate();

        base.Dispose(disposing);
    }

    private void OnStateChanged()
    {
        if (_active && _system.State != null)
            UpdateState(_system.State);
    }

    private void OnMarketChanged()
    {
        if (_active && _system.MarketState != null)
            UpdateMarket(_system.MarketState);
    }

    private void UpdateState(ShipyardShopStateEvent? state)
    {
        _vesselsBox.RemoveAllChildren();
        _upgradesBox.RemoveAllChildren();

        if (state == null)
        {
            _upgradesBox.AddChild(Description("shipyard-shop-loading"));
            _creditsLabel.Text = Loc.GetString("shipyard-shop-balance", ("amount", 0));
            _messageLabel.Visible = false;
            _vesselsBox.AddChild(new Label
            {
                Text = Loc.GetString("shipyard-shop-loading"),
                Modulate = SubtitleColor,
            });
            UpdateMarketView();
            return;
        }

        _creditsLabel.Text = Loc.GetString("shipyard-shop-balance", ("amount", state.Credits));
        if (string.IsNullOrEmpty(state.Message))
        {
            _messageLabel.Visible = false;
            _messageLabel.SetMessage(string.Empty);
        }
        else
        {
            _messageLabel.Visible = true;
            _messageLabel.SetMessage(state.Message, state.Success ? SuccessColor : ErrorColor);
        }

        if (state.Vessels.Count == 0)
        {
            _upgradesBox.AddChild(Description("shipyard-shop-empty"));
            _upgradesBox.AddChild(Description("shipyard-shop-empty-hint"));
            var empty = new RichTextLabel { HorizontalExpand = true };
            empty.SetMessage(Loc.GetString("shipyard-shop-empty"));
            _vesselsBox.AddChild(empty);
            _vesselsBox.AddChild(Description("shipyard-shop-empty-hint"));
        }
        else
        {
            foreach (var vessel in state.Vessels)
            {
                _vesselsBox.AddChild(CreateVesselRow(vessel, state.Credits));
                _upgradesBox.AddChild(CreateUpgrades(vessel, state.Credits));
            }
        }

        UpdateMarketView();
    }

    private Control CreateUpgrades(ShipyardShopVesselEntry vessel, int credits)
    {
        var card = CreateCard();
        var list = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        card.AddChild(list);
        list.AddChild(new Label
        {
            Text = Loc.GetString("shipyard-upgrade-vessel", ("name", vessel.Name), ("slot", vessel.Slot + 1)),
            ClipText = true,
            ToolTip = vessel.Name,
            StyleClasses = { "FontBold" },
        });
        if (vessel.ShieldTier == 0 && vessel.EngineTier == 0 && vessel.ArmamentTier == 0)
        {
            list.AddChild(Description("shipyard-upgrade-unavailable"));
            return card;
        }

        void AddOption(ShipyardUpgrade kind, Control? icon, string text, int cost, string status)
        {
            var row = new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                HorizontalExpand = true,
                SeparationOverride = 8,
            };
            list.AddChild(row);
            if (icon != null)
                row.AddChild(icon);
            var description = new RichTextLabel { HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
            description.SetMessage(text);
            row.AddChild(description);
            if (cost == 0)
            {
                row.AddChild(new Label { Text = Loc.GetString(status), Modulate = SubtitleColor });
                return;
            }

            var buy = new Button
            {
                Text = Loc.GetString("shipyard-upgrade-buy", ("cost", cost)),
                Disabled = credits < cost,
                VerticalAlignment = VAlignment.Center,
                MinSize = new Vector2(160, 32),
            };
            if (buy.Disabled)
                buy.ToolTip = Loc.GetString("shipyard-upgrade-poor");
            buy.OnPressed += _ =>
            {
                buy.Disabled = true;
                _system.RequestUpgrade(vessel, kind);
            };
            row.AddChild(buy);
        }

        if (vessel.ShieldTier > 0)
        {
            AddOption(ShipyardUpgrade.Shield, ShipyardUpgradeIcon.CreateShield(),
                Loc.GetString(vessel.ShieldTier == 2 ? "shipyard-upgrade-advanced" : "shipyard-upgrade-basic"),
                vessel.ShieldCost, "shipyard-upgrade-installed");
        }

        if (vessel.EngineTier > 0)
        {
            var engineTier = vessel.EngineCost > 0 ? vessel.EngineTier + 1 : vessel.EngineTier;
            var engineIcon = vessel.EngineCount > 0 ? ShipyardUpgradeIcon.CreateEngine(engineTier) : null;
            AddOption(ShipyardUpgrade.Engines, engineIcon, Loc.GetString("shipyard-upgrade-engines"),
                vessel.EngineCost,
                vessel.EngineCount == 0 ? "shipyard-upgrade-no-engines" : "shipyard-upgrade-max");
        }

        if (vessel.ArmamentTier > 0)
        {
            var armamentTier = vessel.ArmamentCost > 0 ? vessel.ArmamentTier + 1 : vessel.ArmamentTier;
            var tierName = TierName(vessel.ArmamentTier);
            var text = vessel.ArmamentCost > 0
                ? Loc.GetString("shipyard-upgrade-armament-next", ("tier", tierName),
                    ("next", TierName(vessel.ArmamentTier + 1)), ("count", vessel.ArmamentCount))
                : Loc.GetString("shipyard-upgrade-armament", ("tier", tierName), ("count", vessel.ArmamentCount));
            AddOption(ShipyardUpgrade.Armament, ShipyardUpgradeIcon.CreateArmament(armamentTier), text,
                vessel.ArmamentCost, "shipyard-upgrade-max");
        }

        return card;
    }

    private static string TierName(int tier) => Loc.GetString($"shipyard-upgrade-tier-{Math.Clamp(tier, 1, 3)}");

    private static PanelContainer CreateCard()
    {
        return new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = CardBackgroundColor,
                BorderColor = CardBorderColor,
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 12,
                ContentMarginRightOverride = 12,
                ContentMarginTopOverride = 8,
                ContentMarginBottomOverride = 8,
            },
        };

    }

    private static PanelContainer CreateVesselCard(string vesselId, string name, int damage, string subtitle,
        out BoxContainer row)
    {
        var card = CreateCard();
        row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
        };
        card.AddChild(row);
        AddPreview(row, vesselId);

        var info = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 2,
            VerticalAlignment = VAlignment.Center,
        };
        row.AddChild(info);
        info.AddChild(new Label
        {
            Text = name,
            ToolTip = name,
            ClipText = true,
            StyleClasses = { "FontBold" },
        });
        info.AddChild(new Label
        {
            Text = subtitle,
            ClipText = true,
            ToolTip = subtitle,
            Modulate = SubtitleColor,
        });
        info.AddChild(new Label
        {
            Text = damage > 0
                ? Loc.GetString("shipyard-shop-vessel-damage", ("amount", damage))
                : Loc.GetString("shipyard-shop-vessel-healthy"),
            Modulate = damage > 0 ? ErrorColor : SuccessColor,
        });
        return card;
    }

    private Control CreateVesselRow(ShipyardShopVesselEntry vessel, int credits)
    {
        var card = CreateVesselCard(vessel.Vessel, vessel.Name, vessel.Damage,
            Loc.GetString("shipyard-shop-vessel-slot", ("slot", vessel.Slot + 1)), out var row);

        if (vessel.Damage <= 0)
            return card;

        var button = new Button
        {
            MinSize = new Vector2(0, 32),
            VerticalAlignment = VAlignment.Center,
            Disabled = credits < vessel.RepairCost,
        };
        button.RemoveAllChildren();
        button.AddChild(CreditIcon.CreateButtonContent(
            Loc.GetString("shipyard-shop-vessel-repair", ("amount", vessel.RepairCost))));
        if (credits < vessel.RepairCost)
            button.ToolTip = Loc.GetString("shipyard-shop-vessel-poor", ("amount", vessel.RepairCost));

        var vesselId = vessel.Vessel;
        var slot = vessel.Slot;
        var requestButton = button;
        button.OnPressed += _ =>
        {
            requestButton.Disabled = true;
            _system.RequestRepair(vesselId, slot);
        };
        row.AddChild(button);

        return card;
    }

    private static void AddPreview(BoxContainer row, string vesselId)
    {
        var cache = IoCManager.Resolve<IResourceCache>();
        if (cache.TryGetResource<TextureResource>($"/Textures/_Mini/Interface/Shipyard/Previews/{vesselId}.png",
                out var preview))
        {
            row.AddChild(new TextureRect
            {
                Texture = preview.Texture,
                SetSize = new Vector2(64, 64),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                VerticalAlignment = VAlignment.Center,
            });
        }
    }

    private void UpdateMarket(ShipMarketStateEvent state)
    {
        _creditsLabel.Text = Loc.GetString("shipyard-shop-balance", ("amount", state.Credits));
        if (string.IsNullOrEmpty(state.Message))
        {
            _messageLabel.Visible = false;
            _messageLabel.SetMessage(string.Empty);
        }
        else
        {
            _messageLabel.Visible = true;
            _messageLabel.SetMessage(state.Message, state.Success ? SuccessColor : ErrorColor);
        }

        UpdateMarketView();
    }

    private void UpdateMarketView()
    {
        // Render only while the market tab is open; cached state rebuilds it on every visit.
        if (_tabs.CurrentTab != _marketTab)
            return;

        _marketBox.RemoveAllChildren();

        var shop = _system.State;
        var market = _system.MarketState;
        if (shop == null || market == null)
        {
            _marketBox.AddChild(Description("ship-market-ui-loading"));
            return;
        }

        var localUser = IoCManager.Resolve<IPlayerManager>().LocalUser;
        var mine = market.Listings
            .Where(l => localUser != null && l.Seller == localUser.Value)
            .ToList();

        _marketBox.AddChild(SectionTitle("ship-market-ui-my-listings"));
        if (shop.Vessels.Count == 0)
        {
            _marketBox.AddChild(Description("ship-market-ui-no-stored"));
        }
        else
        {
            foreach (var vessel in shop.Vessels)
            {
                var listing = mine.FirstOrDefault(l => l.Vessel == vessel.Vessel && l.Slot == vessel.Slot);
                _marketBox.AddChild(CreateMarketOwnRow(vessel, listing));
            }
        }

        _marketBox.AddChild(SectionTitle("ship-market-ui-market"));

        var others = market.Listings
            .Where(l => localUser == null || l.Seller != localUser.Value)
            .OrderBy(l => l.Price)
            .ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (others.Count == 0)
        {
            _marketBox.AddChild(Description("ship-market-ui-empty"));
            return;
        }

        foreach (var listing in others)
            _marketBox.AddChild(CreateMarketListingRow(listing, market.Credits));
    }

    private Control CreateMarketOwnRow(ShipyardShopVesselEntry vessel, ShipMarketListing? listing)
    {
        var card = CreateVesselCard(vessel.Vessel, vessel.Name, vessel.Damage,
            Loc.GetString("shipyard-shop-vessel-slot", ("slot", vessel.Slot + 1)), out var row);

        if (listing != null)
        {
            var actions = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                VerticalAlignment = VAlignment.Center,
                SeparationOverride = 4,
            };
            row.AddChild(actions);
            actions.AddChild(new Label
            {
                Text = Loc.GetString("ship-market-ui-listed", ("price", FormatPrice(listing.Price))),
                Modulate = SuccessColor,
                HorizontalAlignment = HAlignment.Right,
            });
            var cancel = CreateMarketButton(Loc.GetString("ship-market-ui-cancel"), true);
            cancel.OnPressed += _ =>
            {
                cancel.Disabled = true;
                _system.RequestCancel(listing.Vessel, listing.Slot);
            };
            actions.AddChild(cancel);
            return card;
        }

        var priceEdit = new LineEdit
        {
            PlaceHolder = Loc.GetString("ship-market-ui-price-placeholder"),
            MinSize = new Vector2(180, 32),
            VerticalAlignment = VAlignment.Center,
            IsValid = text => text.Length == 0 || TryParsePrice(text, out _),
        };
        var listButton = CreateMarketButton(Loc.GetString("ship-market-ui-list"), false);
        var actionsRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = 8,
        };
        actionsRow.AddChild(priceEdit);
        actionsRow.AddChild(listButton);
        row.AddChild(actionsRow);

        void RefreshButton()
        {
            var valid = TryParsePrice(priceEdit.Text, out _);
            listButton.Disabled = !valid;
            listButton.ToolTip = valid ? null : Loc.GetString("ship-market-ui-price-invalid");
        }

        listButton.OnPressed += _ =>
        {
            if (!TryParsePrice(priceEdit.Text, out var price))
                return;
            listButton.Disabled = true;
            _system.RequestList(vessel.Vessel, vessel.Slot, price);
        };
        priceEdit.OnTextChanged += _ => RefreshButton();
        RefreshButton();

        return card;
    }

    private Control CreateMarketListingRow(ShipMarketListing listing, int credits)
    {
        var card = CreateVesselCard(listing.Vessel, listing.Name, listing.Damage,
            Loc.GetString("ship-market-ui-seller", ("seller", listing.SellerName)), out var row);

        var actions = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            VerticalAlignment = VAlignment.Center,
            SeparationOverride = 4,
        };
        row.AddChild(actions);
        var canAfford = credits >= listing.Price;
        actions.AddChild(new Label
        {
            Text = FormatPrice(listing.Price),
            Modulate = canAfford ? SuccessColor : ErrorColor,
            HorizontalAlignment = HAlignment.Right,
        });
        var buy = CreateMarketButton(Loc.GetString("ship-market-ui-buy"), canAfford);
        if (!canAfford)
            buy.ToolTip = Loc.GetString("ship-market-ui-poor", ("price", FormatPrice(listing.Price)));
        buy.OnPressed += _ => ConfirmPurchase(listing);
        actions.AddChild(buy);

        return card;
    }

    private void ConfirmPurchase(ShipMarketListing listing)
    {
        if (_confirmWindow is { Disposed: false })
        {
            _confirmWindow.MoveToFront();
            return;
        }

        var window = new ShipMarketConfirmWindow(listing);
        _confirmWindow = window;
        window.Confirmed += () => _system.RequestPurchase(listing);
        window.OnClose += () => _confirmWindow = null;
        window.OpenCentered();
    }

    private static Button CreateMarketButton(string text, bool enabled)
    {
        return new Button
        {
            Text = text,
            MinSize = new Vector2(150, 32),
            VerticalAlignment = VAlignment.Center,
            Disabled = !enabled,
        };
    }

    private static Label SectionTitle(string key) => new()
    {
        Text = Loc.GetString(key),
        StyleClasses = { "LabelHeading" },
    };

    private static string FormatPrice(int amount) =>
        Loc.GetString("ship-market-ui-price", ("amount", amount));

    private static bool TryParsePrice(string text, out int price) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out price) &&
        price >= ShipMarketLimits.MinPrice && price <= ShipMarketLimits.MaxPrice;
}
