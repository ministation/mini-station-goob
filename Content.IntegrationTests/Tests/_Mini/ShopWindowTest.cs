// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Mini.Shop;
using Content.Client._Mini.ShipyardShop;
using Content.Client.Options.UI;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Регрессия на магазин из меню F10: он открывается без вкладки верфи и не запрашивает
/// её состояние, а магазин из лобби по-прежнему показывает вкладку верфи.
/// </summary>
[TestFixture]
public sealed class ShopWindowTest
{
    [Test]
    public async Task F10ShopHasNoShipyardTabOrRequest()
    {
        // Клиентская система переиспользуется пулом и может хранить состояние верфи с прошлого теста,
        // поэтому для проверки «F10 ничего не запрашивает» нужна чистая пара.
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true });
        var shipyard = pair.Client.System<ShipyardShopUiSystem>();
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        var loc = pair.Client.ResolveDependency<ILocalizationManager>();

        var titles = new List<string>();
        var hasShipyardWidget = true;

        await pair.Client.WaitAssertion(() =>
        {
            using var menu = new EscapeMenu();
            var shopButton = menu.FindControl<Button>("ShopButton");
            Assert.That(shopButton, Is.Not.Null, "в меню F10 пропала кнопка магазина");
            Assert.That(shopButton!.Text, Is.EqualTo(loc.GetString("ui-escape-shop")));
            Press(shopButton);

            var window = FindOpenShop(ui);
            Assert.That(window, Is.Not.Null, "кнопка магазина в меню F10 не открыла окно магазина");

            var tabs = FindControl<TabContainer>(window!);
            Assert.That(tabs, Is.Not.Null, "в окне магазина пропали вкладки");
            for (var i = 0; i < tabs!.ChildCount; i++)
                titles.Add(tabs.GetActualTabTitle(i));
            hasShipyardWidget = FindControls<ShipyardShopWidget>(window!).Any();
        });

        for (var i = 0; i < 60 && shipyard.State == null; i++)
            await pair.RunTicksSync(1);

        var stateAfterF10 = shipyard.State;

        await pair.Client.WaitAssertion(() => FindOpenShop(ui)?.Close());

        Assert.Multiple(() =>
        {
            Assert.That(titles, Is.EqualTo(new[]
            {
                loc.GetString("shop-tab-ghosts"),
                loc.GetString("shop-tab-pets"),
                loc.GetString("shop-tab-bank"),
            }), "в F10-магазине должны быть только вкладки призраков, питомцев и банка");
            Assert.That(hasShipyardWidget, Is.False, "в F10-магазине остался виджет верфи");
            Assert.That(stateAfterF10, Is.Null, "F10-магазин запросил состояние верфи");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LobbyShopStillHasShipyardTab()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var shop = pair.Client.System<ShopUiSystem>();
        var shipyard = pair.Client.System<ShipyardShopUiSystem>();
        var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
        var loc = pair.Client.ResolveDependency<ILocalizationManager>();

        var titles = new List<string>();
        var hasShipyardWidget = false;

        await pair.Client.WaitAssertion(() =>
        {
            shop.OpenWindow();
            var window = FindOpenShop(ui);
            Assert.That(window, Is.Not.Null, "магазин из лобби не открылся");
            var tabs = FindControl<TabContainer>(window!);
            Assert.That(tabs, Is.Not.Null, "в окне магазина пропали вкладки");
            for (var i = 0; i < tabs!.ChildCount; i++)
                titles.Add(tabs.GetActualTabTitle(i));
            hasShipyardWidget = FindControls<ShipyardShopWidget>(window!).Any();
        });

        for (var i = 0; i < 60 && shipyard.State == null; i++)
            await pair.RunTicksSync(1);

        var state = shipyard.State;

        await pair.Client.WaitAssertion(() => FindOpenShop(ui)?.Close());

        Assert.Multiple(() =>
        {
            Assert.That(hasShipyardWidget, Is.True, "в лобби-магазине пропала вкладка верфи");
            Assert.That(titles, Does.Contain(loc.GetString("shop-tab-shipyard")));
            Assert.That(state, Is.Not.Null, "лобби-магазин не запросил состояние верфи");
        });

        await pair.CleanReturnAsync();
    }

    private static void Press(Button button)
    {
        var field = typeof(BaseButton).GetField("OnPressed",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, "у кнопки нет обработчика нажатия");
        var handler = (Action<BaseButton.ButtonEventArgs>?) field!.GetValue(button);
        Assert.That(handler, Is.Not.Null, "кнопка магазина в меню F10 ничего не делает");
        handler!.Invoke(new BaseButton.ButtonEventArgs(button, null!));
    }

    private static ShopWindow? FindOpenShop(IUserInterfaceManager ui) =>
        ui.WindowRoot.Children.OfType<ShopWindow>().FirstOrDefault(window => window.IsOpen);

    private static T? FindControl<T>(Control root) where T : Control
    {
        if (root is T match)
            return match;

        foreach (var child in root.Children)
        {
            if (FindControl<T>(child) is { } nested)
                return nested;
        }

        return null;
    }

    private static IEnumerable<T> FindControls<T>(Control root) where T : Control
    {
        if (root is T match)
            yield return match;

        foreach (var child in root.Children)
        {
            foreach (var nested in FindControls<T>(child))
                yield return nested;
        }
    }
}
