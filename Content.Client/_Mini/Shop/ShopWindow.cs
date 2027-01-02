// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client._Mini.CustomGhost;
using Content.Client._Mini.DonorPets;
using Content.Client._Mini.Payroll.UI;
using Content.Client._Mini.ShipyardShop;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client._Mini.Shop;

/// <summary>
/// Shop shell for the lobby and the F10 menu: every shop lives in its own tab, tabs switch at the top.
/// The shipyard tab is only added when the shop was opened from the lobby.
/// </summary>
public sealed class ShopWindow : DefaultWindow
{
    private readonly GhostShopSystem _ghost;
    private readonly DonorPetUiSystem _pets;
    private readonly ShipyardShopWidget? _shipyard;
    private readonly TabContainer _tabs;
    private readonly PayrollBalancesWidget? _balances;

    public ShopWindow(GhostShopSystem ghost, DonorPetUiSystem pets, ShipyardShopUiSystem shipyard,
        PayrollUiSystem? payroll = null, bool includeShipyard = true)
    {
        _ghost = ghost;
        _pets = pets;

        Title = Loc.GetString("shop-window-title");
        var preferred = new Vector2(1000, 560);
        var viewport = UserInterfaceManager.WindowRoot.Size;
        var available = viewport.X > 0 && viewport.Y > 0
            ? Vector2.Max(Vector2.One, viewport - new Vector2(24))
            : preferred;
        MinSize = Vector2.Min(new Vector2(720, 360), available);
        MaxSize = new Vector2(preferred.X, float.PositiveInfinity);
        SetSize = Vector2.Min(preferred, available);

        var ghostWindow = ghost.CreateEmbeddedWindow();
        var petWindow = pets.CreateEmbeddedWindow();
        _shipyard = includeShipyard ? new ShipyardShopWidget(shipyard) : null;

        _tabs = new TabContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            VerticalExpand = true,
            SeparationOverride = 8,
        };
        Contents.AddChild(root);

        // The single account balance lives in the Bank tab; never duplicate it in the ghost shop header.
        ghostWindow.BalanceBox.Visible = false;

        if (payroll != null)
        {
            _balances = new PayrollBalancesWidget(payroll);
            _balances.HorizontalExpand = true;
            _balances.VerticalExpand = true;
        }

        root.AddChild(_tabs);

        AddTab(ghostWindow, "shop-tab-ghosts");
        AddTab(petWindow, "shop-tab-pets");
        if (_shipyard != null)
            AddTab(_shipyard, "shop-tab-shipyard");
        if (_balances != null)
        {
            _tabs.AddChild(_balances);
            TabContainer.SetTabTitle(_balances, Loc.GetString("shop-tab-bank"));
        }

        OnOpen += () =>
        {
            _balances?.Activate();
            _shipyard?.Activate();
        };
        OnClose += () =>
        {
            _shipyard?.Deactivate();
            _balances?.Deactivate();
            _ghost.ReleaseEmbeddedWindow();
            _pets.ReleaseEmbeddedWindow();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _shipyard?.Deactivate();
            _balances?.Dispose();
        }
        _ghost.ReleaseEmbeddedWindow();
        _pets.ReleaseEmbeddedWindow();
        base.Dispose(disposing);
    }

    private void AddTab(DefaultWindow source, string titleKey)
    {
        var content = source.Contents;
        content.Orphan();
        content.Margin = new Thickness(0);
        content.HorizontalExpand = true;
        content.VerticalExpand = true;

        foreach (var child in content.Children)
        {
            child.HorizontalExpand = true;
            child.VerticalExpand = true;
        }

        _tabs.AddChild(content);
        TabContainer.SetTabTitle(content, Loc.GetString(titleKey));
    }

    private void AddTab(Control content, string titleKey)
    {
        content.Margin = new Thickness(0);
        content.HorizontalExpand = true;
        content.VerticalExpand = true;
        _tabs.AddChild(content);
        TabContainer.SetTabTitle(content, Loc.GetString(titleKey));
    }
}
