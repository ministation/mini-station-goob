// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mini.ShipyardShop;
using Robust.Client.Graphics;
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
            SeparationOverride = 12,
        };
        scroll.AddChild(root);

        var header = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
            Margin = new Thickness(12, 0),
            VerticalAlignment = VAlignment.Center,
        };
        root.AddChild(header);

        header.AddChild(new Label
        {
            Text = Loc.GetString("shipyard-shop-title"),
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

        root.AddChild(new Label
        {
            Text = Loc.GetString("shipyard-shop-subtitle"),
            Modulate = SubtitleColor,
            Margin = new Thickness(12, 0),
        });

        _messageLabel = new RichTextLabel
        {
            Margin = new Thickness(12, 0),
            Visible = false,
        };
        root.AddChild(_messageLabel);

        _vesselsBox = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
            Margin = new Thickness(12, 0),
        };
        root.AddChild(_vesselsBox);

        UpdateState(null);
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

        if (state == null)
        {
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
            _vesselsBox.AddChild(new Label
            {
                Text = Loc.GetString("shipyard-shop-empty"),
                StyleClasses = { "LabelBig" },
            });
            _vesselsBox.AddChild(new Label
            {
                Text = Loc.GetString("shipyard-shop-empty-hint"),
                Modulate = SubtitleColor,
            });
            return;
        }

        foreach (var vessel in state.Vessels)
            _vesselsBox.AddChild(CreateVesselRow(vessel, state.Credits));
    }

    private Control CreateVesselRow(ShipyardShopVesselEntry vessel, int credits)
    {
        var card = new PanelContainer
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

        var row = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            HorizontalExpand = true,
            SeparationOverride = 12,
        };
        card.AddChild(row);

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

        var damaged = vessel.Damage > 0;
        var button = new Button
        {
            Text = damaged
                ? Loc.GetString("shipyard-shop-vessel-repair", ("amount", vessel.RepairCost))
                : Loc.GetString("shipyard-shop-vessel-healthy"),
            MinSize = new Vector2(300, 32),
            VerticalAlignment = VAlignment.Center,
            Disabled = !damaged || credits < vessel.RepairCost,
        };
        if (damaged && credits < vessel.RepairCost)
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
