// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Mini.Shuttles.UI;
using Content.Shared.Materials;
using Content.Shared.Shuttles.Components;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Mini;

/// <summary>
/// Runtime checks for the ship weapon fabricator window: blueprint catalog, installed blueprint states,
/// browsing other blueprints, fabrication progress and the empty state.
/// </summary>
[TestFixture]
public sealed class ShipWeaponFabricatorWindowTest
{
    [Test]
    public async Task WindowReflectsInstalledBlueprintAndProgress()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });

        await pair.Client.WaitAssertion(() =>
        {
            var entMan = pair.Client.EntMan;
            var timing = pair.Client.ResolveDependency<IGameTiming>();
            var materialStorage = pair.Client.System<SharedMaterialStorageSystem>();
            var fabricator = entMan.SpawnEntity(null, MapCoordinates.Nullspace);
            entMan.EnsureComponent<MaterialStorageComponent>(fabricator);
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Steel", 500), Is.True, "test setup: steel");
            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Plastic", 200), Is.True, "test setup: plastic");

            using var window = new ShipWeaponFabricatorMenu();
            window.SetEntity(fabricator);

            var list = window.FindControl<BoxContainer>("BlueprintList");
            Assert.That(list, Is.Not.Null, "fabricator window is missing the blueprint list");
            Assert.That(list!.ChildCount, Is.EqualTo(14), "blueprint list must show all 8 weapon and 6 ammo blueprints");
            Assert.That(FindRow(list, Loc.GetString("ent-MiniShuttleMachineGunAmmoCircuitboard")), Is.Not.Null,
                "machine gun ammo blueprint row is missing from the catalog");

            var empty = window.FindControl<BoxContainer>("EmptyState")!;
            var details = window.FindControl<BoxContainer>("DetailsView")!;
            var status = window.FindControl<Label>("StatusLabel")!;
            var hint = window.FindControl<Label>("SelectHintLabel")!;
            var eject = window.FindControl<Button>("EjectButton")!;
            var progress = window.FindControl<BoxContainer>("ProgressContainer")!;
            Assert.That(empty.Visible, Is.True, "empty state must be visible before a blueprint is selected");

            var blueprint = new EntProtoId("MiniShuttleMachineGunCircuitboard");
            window.UpdateState(new ShipWeaponFabricatorBuiState(blueprint, false, TimeSpan.Zero, true));

            Assert.Multiple(() =>
            {
                Assert.That(empty.Visible, Is.False, "empty state must hide for an installed blueprint");
                Assert.That(details.Visible, Is.True, "installed blueprint details are not shown");
                Assert.That(window.FindControl<Label>("DetailsNameLabel")!.Text,
                    Is.EqualTo(Loc.GetString("ent-MiniShuttleMachineGunCircuitboard")), "wrong blueprint name in details");
                Assert.That(status.Visible, Is.True, "installed blueprint status must be visible");
                Assert.That(status.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-status-ready")),
                    "installed blueprint with enough materials must be ready");
                Assert.That(eject.Visible, Is.True, "eject button is missing for an installed blueprint");
                Assert.That(eject.Disabled, Is.False, "ejecting must be allowed while idle");
                Assert.That(progress.Visible, Is.False, "progress bar is visible while idle");
            });

            // Browsing another blueprint must not hide the installed one's eject button or status.
            var laserName = Loc.GetString("ent-MiniShuttleLaserCircuitboard");
            var laserRow = FindRow(list, laserName);
            Assert.That(laserRow, Is.Not.Null, "laser blueprint row is missing from the catalog");
            Press(laserRow!);
            Assert.Multiple(() =>
            {
                Assert.That(window.FindControl<Label>("DetailsNameLabel")!.Text, Is.EqualTo(laserName),
                    "clicking a row must show that blueprint in details");
                Assert.That(eject.Visible, Is.True, "eject must stay available while browsing another blueprint");
                Assert.That(eject.Disabled, Is.False, "ejecting the installed blueprint must stay allowed while browsing");
                Assert.That(hint.Visible, Is.True, "occupied hint must show while browsing another blueprint");
                Assert.That(hint.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-occupied-hint")),
                    "occupied hint must explain that another blueprint is installed");
                Assert.That(status.Visible, Is.False, "installed blueprint status must hide while another blueprint is selected");
            });

            var gunRow = FindRow(list, Loc.GetString("ent-MiniShuttleMachineGunCircuitboard"));
            Assert.That(gunRow, Is.Not.Null, "machine gun blueprint row is missing from the catalog");
            Press(gunRow!);
            Assert.That(status.Visible, Is.True, "selecting the installed blueprint must show its status again");
            Assert.That(hint.Visible, Is.False, "hint must hide when the installed blueprint is selected");

            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Steel", -500), Is.True, "test setup: drain steel");
            window.UpdateState(new ShipWeaponFabricatorBuiState(blueprint, false, TimeSpan.Zero, true));
            Assert.That(status.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-status-missing")),
                "installed blueprint without materials must report missing materials");

            Assert.That(materialStorage.TryChangeMaterialAmount(fabricator, "Steel", 500), Is.True, "test setup: refill steel");
            window.UpdateState(new ShipWeaponFabricatorBuiState(blueprint, true, timing.CurTime + TimeSpan.FromSeconds(4), true));
            Assert.Multiple(() =>
            {
                Assert.That(status.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-status-fabricating")),
                    "active fabrication must be reported");
                Assert.That(progress.Visible, Is.True, "progress bar must appear during fabrication");
                Assert.That(eject.Disabled, Is.True, "ejecting must be blocked during fabrication");
                Assert.That(eject.ToolTip, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-busy")),
                    "blocked eject must explain that the fabricator is busy");
            });

            // Browsing another blueprint during fabrication must still show the actual machine progress.
            Press(laserRow!);
            Assert.Multiple(() =>
            {
                Assert.That(window.FindControl<Label>("DetailsNameLabel")!.Text, Is.EqualTo(laserName),
                    "browsing must stay possible during fabrication");
                Assert.That(status.Visible, Is.True, "fabrication status must stay visible while browsing");
                Assert.That(status.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-status-fabricating")),
                    "fabrication status must be shown for the installed blueprint while browsing");
                Assert.That(hint.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-busy-hint")),
                    "busy hint must explain why the selected blueprint cannot be inserted");
                Assert.That(progress.Visible, Is.True, "progress bar must stay visible while browsing during fabrication");
                Assert.That(eject.Disabled, Is.True, "ejecting must stay blocked while browsing during fabrication");
            });

            window.UpdateState(new ShipWeaponFabricatorBuiState(null, false, TimeSpan.Zero, true));
            Assert.Multiple(() =>
            {
                Assert.That(empty.Visible, Is.False, "selected blueprint must stay in details after fabrication");
                Assert.That(hint.Visible, Is.True, "missing hint to insert the blueprint after fabrication");
                Assert.That(hint.Text, Is.EqualTo(Loc.GetString("ship-weapon-fabricator-ui-select-hint")),
                    "select hint must return after fabrication");
                Assert.That(eject.Visible, Is.False, "eject button must hide when no blueprint is installed");
                Assert.That(progress.Visible, Is.False, "progress bar must hide after fabrication");
            });

            entMan.DeleteEntity(fabricator);
        });

        await pair.CleanReturnAsync();
    }

    private static ContainerButton? FindRow(BoxContainer list, string blueprintName)
    {
        return list.Children.OfType<ContainerButton>()
            .FirstOrDefault(row => FindControls<Label>(row).Any(label => label.Text == blueprintName));
    }

    private static void Press(BaseButton button)
    {
        var field = typeof(BaseButton).GetField("OnPressed", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, "button has no press handler");
        var handler = (Action<BaseButton.ButtonEventArgs>?) field!.GetValue(button);
        Assert.That(handler, Is.Not.Null, "button press handler is empty");
        handler!.Invoke(new BaseButton.ButtonEventArgs(button, null!));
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
