// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

#nullable enable

using System.Collections.Generic;
using System.Numerics;
using Content.Client._Mini.CustomGhost;
using Content.Shared._Mini.CustomGhost;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.Ghost;

/// <summary>
/// Регрессия на "меню магазина призраков на весь экран": окно компактное и без вкладок,
/// карточки тем его не растягивают.
/// </summary>
[TestFixture]
public sealed class GhostShopWindowTest
{
    [Test]
    public async Task WindowIsCompact()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var shop = pair.Client.System<GhostShopSystem>();

        GhostShopWindow window = default!;
        Vector2 minSize = default;
        var hasTabs = true;

        await pair.Client.WaitAssertion(() =>
        {
            window = new GhostShopWindow(shop);

            var state = new GhostShopStateEvent(
                100,
                new List<GhostThemeEntry>
                {
                    // Обычная тема за монеты и тема за наигранное время: вторая строит таймер с часами.
                    new("GhostThemeDefault", "Обычный", "", 10, 0, false, false, "", ""),
                    new("GhostThemePumpkin", "Тыквенный", "", 0, 10, false, false, "", ""),
                },
                null,
                3600);

            window.UpdateState(state);

            hasTabs = FindTabs(window.Contents) != null;
            minSize = window.MinSize;
            window.Dispose();
        });

        await pair.CleanReturnAsync();

        Assert.Multiple(() =>
        {
            Assert.That(hasTabs, Is.False, "в магазине призраков снова появились вкладки");
            Assert.That(minSize.X, Is.LessThan(900), "окно магазина снова на весь экран по ширине");
            Assert.That(minSize.Y, Is.LessThan(700), "окно магазина снова на весь экран по высоте");
        });
    }


    /// <summary>
    /// Регрессия: у кнопки "Собрать" темы за наигранное время было два обработчика OnPressed
    /// (общий и ветки playtime), поэтому одно нажатие слало два GhostShopBuyRequestEvent.
    /// Второй запрос вставлял ту же строку player_antag_token и падал на unique-индексе.
    /// </summary>
    [Test]
    public async Task ClaimButtonHasSingleBuyHandler()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var shop = pair.Client.System<GhostShopSystem>();

        var handlerCount = -1;
        await pair.Client.WaitAssertion(() =>
        {
            using var window = new GhostShopWindow(shop);
            window.UpdateState(new GhostShopStateEvent(
                0,
                new List<GhostThemeEntry>
                {
                    new("GhostThemePumpkin", "Тыквенный", "", 0, 10, false, false, "", ""),
                },
                null,
                10 * 3600));

            var claim = FindButton(window.Contents, Loc.GetString("ghost-shop-btn-claim"));
            Assert.That(claim, Is.Not.Null, "кнопка получения темы за наигранное время не найдена");

            var field = typeof(BaseButton).GetField("OnPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "у BaseButton нет поля события OnPressed");
            var handler = (Action<BaseButton.ButtonEventArgs>?) field!.GetValue(claim);
            handlerCount = handler?.GetInvocationList().Length ?? 0;
        });

        await pair.CleanReturnAsync();

        Assert.That(handlerCount, Is.EqualTo(1),
            "одно нажатие 'Собрать' должно отправлять один запрос покупки");
    }

    private static Button? FindButton(Control root, string labelText)
    {
        if (root is Button button && ContainsLabel(button, labelText))
            return button;

        foreach (var child in root.Children)
        {
            if (FindButton(child, labelText) is { } nested)
                return nested;
        }

        return null;
    }

    private static bool ContainsLabel(Control root, string text)
    {
        if (root is Label label && label.Text == text)
            return true;

        foreach (var child in root.Children)
        {
            if (ContainsLabel(child, text))
                return true;
        }

        return false;
    }

    private static TabContainer? FindTabs(Control root)
    {
        foreach (var child in root.Children)
        {
            if (child is TabContainer tabs)
                return tabs;

            if (FindTabs(child) is { } nested)
                return nested;
        }

        return null;
    }
}
