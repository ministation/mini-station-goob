// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;
using Content.Client._Mini.AntagTokens;
using Content.Client._Mini.CustomGhost;
using Content.Client._Mini.DonorPets;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Client._Mini.Shop;

/// <summary>
/// Lobby shop shell: every shop lives in its own tab, tabs switch at the top.
/// </summary>
public sealed class ShopWindow : DefaultWindow
{
    private readonly GhostShopSystem _ghost;
    private readonly AntagTokenUiSystem _antag;
    private readonly DonorPetUiSystem _pets;
    private readonly TabContainer _tabs;

    public ShopWindow(GhostShopSystem ghost, AntagTokenUiSystem antag, DonorPetUiSystem pets)
    {
        _ghost = ghost;
        _antag = antag;
        _pets = pets;

        Title = Loc.GetString("shop-window-title");
        MinSize = new Vector2(1000, 650);
        MaxSize = new Vector2(1000, float.PositiveInfinity);
        SetSize = new Vector2(1000, 700);

        var ghostWindow = ghost.CreateEmbeddedWindow();
        var antagWindow = antag.CreateEmbeddedWindow();
        var petWindow = pets.CreateEmbeddedWindow();

        _tabs = new TabContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        };
        Contents.AddChild(_tabs);

        AddTab(ghostWindow, "shop-tab-ghosts");
        AddTab(antagWindow, "shop-tab-antags");
        AddTab(petWindow, "shop-tab-pets");

        OnClose += () =>
        {
            _ghost.ReleaseEmbeddedWindow();
            _antag.ReleaseEmbeddedWindow();
            _pets.ReleaseEmbeddedWindow();
        };
    }

    protected override void Dispose(bool disposing)
    {
        _ghost.ReleaseEmbeddedWindow();
        _antag.ReleaseEmbeddedWindow();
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
}
