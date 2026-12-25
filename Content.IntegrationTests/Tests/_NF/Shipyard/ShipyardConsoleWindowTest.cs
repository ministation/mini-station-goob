// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._NF.Shipyard.UI;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._NF.Shipyard;

/// <summary>
/// Регрессия на окно верфи: поиск фильтрует только вкладку «Верфь», а фильтр «Мои шаттлы»
/// не нужен, потому что купленные шаттлы живут во вкладке «Док».
/// </summary>
[TestFixture]
public sealed class ShipyardConsoleWindowTest
{
    [Test]
    public async Task SearchFiltersYardOnlyAndDockHasCardRows()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });

        await pair.Client.WaitAssertion(() =>
        {
            using var window = new ShipyardConsoleMenu();
            var state = new ShipyardConsoleInterfaceState(
                100000,
                true,
                new List<ProtoId<VesselPrototype>> { "Aegis", "Cleric" });
            state.Owned.Add(new ShipyardOwnedVessel("Aegis", 0, false, 0, 0, 0, 0, 0, 0, 0, 42000));
            window.UpdateState(state);

            var tabs = FindControl<TabContainer>(window);
            var search = FindControl<LineEdit>(window);
            Assert.That(tabs, Is.Not.Null, "в окне верфи пропали вкладки");
            Assert.That(search, Is.Not.Null, "в окне верфи пропало поле поиска");
            Assert.That(search!.Visible, Is.True, "поиск должен быть виден на вкладке «Верфь»");

            var rows = FindControls<VesselRow>(window).ToList();
            Assert.That(rows, Has.Count.EqualTo(2), "в каталоге должны быть обе строки шаттлов");

            var noMatches = FindControlByText<Label>(window, Loc.GetString("shipyard-console-no-match"));
            Assert.That(noMatches, Is.Not.Null, "нет подписи об отсутствии совпадений");
            Assert.That(noMatches!.Visible, Is.False, "подпись об отсутствии совпадений видна без запроса");

            search.SetText("Cleric", invokeEvent: true);
            Assert.That(rows.Count(row => row.Visible), Is.EqualTo(1), "поиск по ID не оставил одну строку");
            var clericName = Loc.GetString("shipyard-vessel-cleric-name");
            Assert.That(FindVisibleRowWithText(rows, clericName), Is.True, "поиск не нашёл шаттл Cleric");
            Assert.That(noMatches.Visible, Is.False, "подпись об отсутствии совпадений видна при совпадении");

            search.SetText("no-such-vessel", invokeEvent: true);
            Assert.That(rows.Any(row => row.Visible), Is.False, "неизвестный запрос не скрыл все строки");
            Assert.That(noMatches.Visible, Is.True, "подпись об отсутствии совпадений не появилась");

            search.SetText(string.Empty, invokeEvent: true);
            Assert.That(rows.All(row => row.Visible), Is.True, "очистка поиска не вернула все строки");

            tabs!.CurrentTab = 1;
            Assert.That(search.Visible, Is.False, "на вкладке «Док» поиск не должен показываться");

            var ownedRows = FindControls<OwnedVesselRow>(window).ToList();
            Assert.That(ownedRows, Has.Count.EqualTo(1), "во вкладке «Док» нет строки купленного шаттла");
            Assert.That(ownedRows[0].MouseFilter, Is.EqualTo(Control.MouseFilterMode.Pass),
                "карточка в «Доке» не ловит наведение");
            Assert.That(ownedRows[0].PanelOverride, Is.InstanceOf<StyleBoxFlat>(),
                "карточка в «Доке» потеряла тёмный стиль");

            tabs.CurrentTab = 0;
            Assert.That(search.Visible, Is.True, "поиск не вернулся на вкладке «Верфь»");
        });

        await pair.CleanReturnAsync();
    }

    [TestCase(830, 590)]
    [TestCase(640, 400)]
    public async Task LongDescriptionWrapsInsideItsColumn(int width, int height)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });

        await pair.Client.WaitAssertion(() =>
        {
            using var window = new ShipyardConsoleMenu();
            var state = new ShipyardConsoleInterfaceState(100000, true,
                new List<ProtoId<VesselPrototype>> { "Charon", "Aegis" });
            window.UpdateState(state);

            var size = new Vector2(width, height);
            window.SetSize = size;
            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

            var charonName = Loc.GetString("shipyard-vessel-charon-name");
            var row = FindControls<VesselRow>(window)
                .FirstOrDefault(r => FindControlByText<Control>(r, charonName) is not null);
            Assert.That(row, Is.Not.Null, "в каталоге нет строки шаттла Charon");

            var desc = FindControls<RichTextLabel>(row!)
                .OrderByDescending(label => label.Text?.Length ?? 0)
                .First();
            var purchase = FindControls<Button>(row!)
                .FirstOrDefault(button => button.Text == Loc.GetString("shipyard-console-purchase"));
            Assert.That(purchase, Is.Not.Null, "в строке шаттла пропала кнопка покупки");
            Assert.That(purchase!.Parent, Is.Not.Null, "у кнопки покупки пропала колонка цены");

            Assert.That(desc.Width, Is.GreaterThan(0f), "у описания нет ширины колонки");
            Assert.That(desc.GlobalRect.Right, Is.LessThanOrEqualTo(purchase.Parent!.GlobalRect.Left + 0.5f),
                "описание залезает на колонку с ценой и кнопкой");
            Assert.That(desc.DesiredSize.X, Is.LessThanOrEqualTo(desc.Width + 0.5f),
                "длинное описание не переносится по ширине своей колонки");
            Assert.That(desc.DesiredSize.Y, Is.GreaterThan(32f),
                "длинное описание не разбилось на несколько строк");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DeployedVesselRowHasReturnToDockAndUpgradeIcons()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });

        await pair.Client.WaitAssertion(() =>
        {
            using var window = new ShipyardConsoleMenu();
            var state = new ShipyardConsoleInterfaceState(100000, true,
                new List<ProtoId<VesselPrototype>> { "Garden" });
            state.Owned.Add(new ShipyardOwnedVessel("Aegis", 0, true, 0, 0, 1, 50000, 1, 2, 10000, 42000));
            state.Owned.Add(new ShipyardOwnedVessel("Aegis", 1, false, 0, 0, 1, 50000, 1, 2, 10000, 42000));
            window.UpdateState(state);

            var tabs = FindControl<TabContainer>(window);
            Assert.That(tabs, Is.Not.Null, "в окне верфи пропали вкладки");
            tabs!.CurrentTab = 1;
            var size = new Vector2(830, 590);
            window.SetSize = size;
            window.Measure(size);
            window.Arrange(UIBox2.FromDimensions(Vector2.Zero, size));

            var rows = FindControls<OwnedVesselRow>(window).ToList();
            Assert.That(rows, Has.Count.EqualTo(2), "во вкладке «Док» нет строк купленных шаттлов");

            var buttons = FindControls<Button>(rows[0]).Select(button => button.Text).ToList();
            Assert.That(buttons, Does.Contain(Loc.GetString("shipyard-console-return-to-dock")),
                "для deployed экспедиционной строки на не-экспедиционной консоли нет кнопки возврата в док");
            Assert.That(buttons, Does.Not.Contain(Loc.GetString("shipyard-console-recall")),
                "у deployed шаттла не должно быть кнопки вызова из ангара");
            var storedTexts = new List<string>();
            CollectTexts(rows[1], storedTexts);
            Assert.That(storedTexts, Does.Contain(Loc.GetString("shipyard-console-no-dock")),
                "у stored экспедиционной строки должна остаться заглушка вместо вызова");
            Assert.That(FindControls<Button>(rows[1]).Select(button => button.Text),
                Does.Not.Contain(Loc.GetString("shipyard-console-recall")),
                "stored экспедиционный шаттл нельзя вызвать с не-экспедиционной консоли");

            var thrusterLayers = FindControls<AnimatedTextureRect>(rows[0]).ToList();
            Assert.That(thrusterLayers, Has.Count.EqualTo(3),
                "иконка двигателя должна состоять из корпуса, свечения уровня и сопла");
            Assert.That(thrusterLayers.All(layer => layer.DisplayRect.Texture != null), Is.True,
                "иконка двигателя не загрузила текстуры");
            Assert.That(thrusterLayers.All(layer => layer.Width > 0 && layer.Height > 0), Is.True,
                "иконка двигателя не получила размер при раскладке");
            var thrusterRects = thrusterLayers.Select(layer => layer.DisplayRect).ToHashSet();
            var shieldRects = FindControls<TextureRect>(rows[0])
                .Where(rect => !thrusterRects.Contains(rect) && rect.Texture?.Size == new Vector2i(32, 32))
                .ToList();
            Assert.That(shieldRects, Is.Not.Empty, "не загрузилась иконка поля дефлекторного щита");
            Assert.That(shieldRects.Any(rect => rect.Width > 0 && rect.Height > 0), Is.True,
                "иконка поля дефлекторного щита не получила размер при раскладке");

            var texts = new List<string>();
            CollectTexts(rows[0], texts);
            Assert.That(texts, Does.Contain(Loc.GetString("shipyard-upgrade-engines")),
                "у улучшения двигателей пропала подпись");
            Assert.That(texts.Any(text => text.Contains("m/s") || text.Contains("→")), Is.False,
                "в строке улучшения двигателей остались числовые подписи уровня и скорости");
        });

        await pair.CleanReturnAsync();
    }

    private static bool FindVisibleRowWithText(IEnumerable<VesselRow> rows, string text)
    {
        return rows.Any(row => row.Visible && FindControlByText<Control>(row, text) != null);
    }

    private static void CollectTexts(Control root, List<string> texts)
    {
        switch (root)
        {
            case Label label when label.Text != null:
                texts.Add(label.Text);
                break;
            case RichTextLabel rich when rich.Text != null:
                texts.Add(rich.Text);
                break;
        }

        foreach (var child in root.Children)
            CollectTexts(child, texts);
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

    private static T? FindControlByText<T>(Control root, string text) where T : Control
    {
        if (root is T match && HasText(match, text))
            return match;

        foreach (var child in root.Children)
        {
            if (FindControlByText<T>(child, text) is { } nested)
                return nested;
        }

        return null;
    }

    private static bool HasText(Control control, string text)
    {
        return control switch
        {
            Label label => label.Text == text,
            RichTextLabel rich => rich.Text == text,
            _ => false,
        };
    }
}
