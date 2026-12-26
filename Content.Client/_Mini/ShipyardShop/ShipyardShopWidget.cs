// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client._Mini.Payroll;
using Content.Shared._Mini.ShipyardShop;
using Robust.Client.Graphics;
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
        refresh.OnPressed += _ => _system.RequestState();
        header.AddChild(refresh);

        _messageLabel = new RichTextLabel
        {
            HorizontalExpand = true,
            Visible = false,
        };
        root.AddChild(_messageLabel);

        var tabs = new TabContainer { HorizontalExpand = true, VerticalExpand = true };
        root.AddChild(tabs);
        _vesselsBox = AddPage(tabs, "shipyard-repairs", "shipyard-shop-subtitle");
        _upgradesBox = AddPage(tabs, "shipyard-upgrades", "shipyard-upgrade-hint");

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
        _system.RequestState();
        if (_system.State != null)
            UpdateState(_system.State);
    }

    public void Deactivate()
    {
        if (!_active)
            return;

        _active = false;
        _system.StateChanged -= OnStateChanged;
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
            return;
        }

        foreach (var vessel in state.Vessels)
        {
            _vesselsBox.AddChild(CreateVesselRow(vessel, state.Credits));
            _upgradesBox.AddChild(CreateUpgrades(vessel, state.Credits));
        }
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

    private Control CreateVesselRow(ShipyardShopVesselEntry vessel, int credits)
    {
        var card = CreateCard();
        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
        };
        card.AddChild(row);

        var cache = IoCManager.Resolve<IResourceCache>();
        if (cache.TryGetResource<TextureResource>($"/Textures/_Mini/Interface/Shipyard/Previews/{vessel.Vessel}.png",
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
            Text = vessel.Name,
            ToolTip = vessel.Name,
            ClipText = true,
            StyleClasses = { "FontBold" },
        });
        info.AddChild(new Label
        {
            Text = Loc.GetString("shipyard-shop-vessel-slot", ("slot", vessel.Slot + 1)),
            Modulate = SubtitleColor,
        });
        info.AddChild(new Label
        {
            Text = vessel.Damage > 0
                ? Loc.GetString("shipyard-shop-vessel-damage", ("amount", vessel.Damage))
                : Loc.GetString("shipyard-shop-vessel-healthy"),
            Modulate = vessel.Damage > 0 ? ErrorColor : SuccessColor,
        });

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
}
