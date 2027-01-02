// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

// SPDX-FileCopyrightText: 2026 Mini Station
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

#nullable enable

using System.Collections.Generic;
using System.Linq;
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
    public async Task CardsScrollHorizontally()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var shop = pair.Client.System<GhostShopSystem>();

        var horizontalScroll = false;
        await pair.Client.WaitAssertion(() =>
        {
            using var window = new GhostShopWindow(shop);
            window.UpdateState(new GhostShopStateEvent(
                100,
                new List<GhostThemeEntry>
                {
                    new("GhostThemeDefault", "Обычный", "Обычный призрак", 0, 0, true, true, "Mobs/Ghosts/ghost_human.rsi", "animated"),
                    new("GhostThemePink", "Розовый", "Нежный розовый дух", 90, 0, false, false, "_Mini/Ghosts/pink_ghost_human.rsi", "animated"),
                },
                null,
                0));

            horizontalScroll = FindControl<ScrollContainer>(window.Contents) is
                { HScrollEnabled: true, VScrollEnabled: false };
        });

        await pair.CleanReturnAsync();

        Assert.That(horizontalScroll, Is.True, "карточки призраков должны листаться по горизонтали");
    }

    [Test]
    public async Task ClaimButtonHasSingleBuyHandler()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var shop = pair.Client.System<GhostShopSystem>();

        var handlerCounts = new List<int>();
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

            var claims = new List<Button>();
            CollectButtons(window.Contents, Loc.GetString("ghost-shop-btn-claim"), claims);
            Assert.That(claims, Is.Not.Empty, "кнопка получения темы за наигранное время не найдена");

            var field = typeof(BaseButton).GetField("OnPressed",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "у BaseButton нет поля события OnPressed");
            foreach (var claim in claims)
            {
                var handler = (Action<BaseButton.ButtonEventArgs>?) field!.GetValue(claim);
                handlerCounts.Add(handler?.GetInvocationList().Length ?? 0);
            }
        });

        await pair.CleanReturnAsync();

        Assert.That(handlerCounts, Is.Not.Empty, "кнопка получения темы за наигранное время не найдена");
        Assert.That(handlerCounts.All(count => count == 1), Is.True,
            "одно нажатие 'Собрать' должно отправлять один запрос покупки");
    }

    private static void CollectButtons(Control root, string labelText, List<Button> buttons)
    {
        if (root is Button button && ContainsLabel(button, labelText))
            buttons.Add(button);

        foreach (var child in root.Children)
            CollectButtons(child, labelText, buttons);
    }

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
