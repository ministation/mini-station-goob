// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System.Collections.Generic;
using System.Linq;
using Content.Client._NF.Shipyard.UI;
using Content.Shared._NF.Shipyard.BUI;
using Content.Shared._NF.Shipyard.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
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

    private static bool FindVisibleRowWithText(IEnumerable<VesselRow> rows, string text)
    {
        return rows.Any(row => row.Visible && FindControlByText<Control>(row, text) != null);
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
