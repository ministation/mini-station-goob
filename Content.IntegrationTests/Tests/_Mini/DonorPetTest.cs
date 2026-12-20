// SPDX-License-Identifier: LicenseRef-tgstation-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._Mini.CustomGhost;
using Content.Client._Mini.DonorPets;
using Content.Client._Mini.Payroll.UI;
using Content.Client._Mini.Shop;
using Content.Goobstation.Shared.Jiggle;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Mini.CustomGhost;
using Content.Shared._Mini.DonorPets;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nyanotrasen.Holograms;
using Content.Shared.Nutrition.Components;
using NUnit.Framework;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Mini;

[TestFixture]
public sealed class DonorPetTest
{
    [Test]
    public async Task DonorPetPrototypesAreValidPets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();
        var locMan = server.ResolveDependency<ILocalizationManager>();

        await server.WaitAssertion(() =>
        {
            var prototypes = server.ProtoMan;
            var choices = prototypes.EnumeratePrototypes<DonorPetPrototype>().ToList();

            Assert.That(choices, Is.Not.Empty);
            Assert.That(choices.Select(choice => choice.Tier).Distinct(), Is.EquivalentTo(new[] { 1, 2, 3, 4, 5 }));
            Assert.That(locMan.HasString("donor-pet-requires"), Is.True, "нет строки требования уровня для карточки");

            for (var tier = 1; tier <= 5; tier++)
                Assert.That(locMan.HasString($"donor-pet-tier-{tier}"), Is.True, $"нет названия уровня поддержки {tier}");

            foreach (var choice in choices)
            {
                Assert.That(choice.Tier, Is.InRange(1, 5), choice.ID);
                Assert.That(locMan.HasString(choice.Name.Id), Is.True, $"нет имени питомца {choice.ID}");
                Assert.That(locMan.HasString(choice.Description.Id), Is.True, $"нет описания питомца {choice.ID}");
                Assert.That(prototypes.HasIndex<EntityPrototype>(choice.Pet), Is.True, choice.ID);

                var pet = server.EntMan.Spawn(choice.Pet);
                Assert.That(server.EntMan.HasComponent<DonorPetComponent>(pet), Is.True, choice.ID);
                Assert.That(server.EntMan.HasComponent<GodmodeComponent>(pet), Is.False,
                    $"{choice.ID}: питомцы больше не бессмертны");
                Assert.That(server.EntMan.HasComponent<ButcherableComponent>(pet), Is.False, choice.ID);
                Assert.That(server.EntMan.HasComponent<GhostRoleComponent>(pet), Is.False, choice.ID);

                server.EntMan.DeleteEntity(pet);
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LobbyWindowBuildsPreviewForEveryPet()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var system = client.System<DonorPetUiSystem>();

        var expected = 0;
        var previews = 0;
        var requirementLabels = 0;
        var hiddenRequirements = 0;
        var horizontalScroll = false;
        await client.WaitAssertion(() =>
        {
            var prototypes = client.ProtoMan;
            var choices = prototypes.EnumeratePrototypes<DonorPetPrototype>()
                .OrderBy(choice => choice.Order)
                .ThenBy(choice => choice.ID)
                .ToList();

            expected = choices.Count;
            var entries = choices.Select(choice => new DonorPetEntry(choice.ID, choice.Tier, true, false)).ToList();

            using var window = new DonorPetWindow(system, prototypes);
            window.UpdateState(new DonorPetState(3, null, entries));

            previews = CountPrototypeViews(window.Contents);
            horizontalScroll = FindControl<ScrollContainer>(window.Contents) is
                { HScrollEnabled: true, VScrollEnabled: false };
            var requirementTexts = choices
                .Select(choice => Loc.GetString("donor-pet-requires",
                    ("tier", Loc.GetString($"donor-pet-tier-{choice.Tier}"))))
                .ToHashSet();
            var labels = new List<Label>();
            CollectLabels(window.Contents, labels);
            var requirements = labels.Where(label => requirementTexts.Contains(label.Text)).ToList();
            requirementLabels = requirements.Count;
            hiddenRequirements = requirements.Count(label => label.Modulate.A == 0f);
            Assert.That(window.MinSize.X, Is.LessThan(1100), "окно не должно растягиваться на весь экран");
            Assert.That(window.MinSize.Y, Is.LessThan(700), "окно не должно быть слишком высоким");
        });

        await pair.CleanReturnAsync();

        Assert.That(previews, Is.EqualTo(expected + 1), "у каждой карточки и у большого превью должен быть свой вид питомца");
        Assert.That(requirementLabels, Is.EqualTo(expected), "у каждой карточки должна быть строка требуемого уровня поддержки");
        Assert.That(hiddenRequirements, Is.EqualTo(expected), "требование уровня должно быть скрыто до наведения на карточку");
        Assert.That(horizontalScroll, Is.True, "карточки питомцев должны листаться по горизонтали");
    }

    [Test]
    public async Task LobbyPetCardsAreAnimated()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var system = client.System<DonorPetUiSystem>();

        var views = 0;
        var animated = 0;
        var enlarged = 0;
        await client.WaitAssertion(() =>
        {
            var prototypes = client.ProtoMan;
            var choices = prototypes.EnumeratePrototypes<DonorPetPrototype>()
                .OrderBy(choice => choice.Order)
                .ThenBy(choice => choice.ID)
                .ToList();
            var entries = choices.Select(choice => new DonorPetEntry(choice.ID, choice.Tier, true, false)).ToList();

            using var window = new DonorPetWindow(system, prototypes);
            window.UpdateState(new DonorPetState(3, null, entries));
            window.OpenCentered();
            CollectPetViews(window.Contents, ref views, ref animated, ref enlarged);
            window.Close();
        });

        await pair.CleanReturnAsync();

        Assert.That(views, Is.GreaterThan(0), "в окне питомцев должны быть превью");
        Assert.That(enlarged, Is.EqualTo(views), "спрайты питомцев должны заполнять карточку и превью");
        Assert.That(animated, Is.EqualTo(views), "карточки и превью питомцев должны проигрывать анимацию движения");
    }

    [Test]
    public async Task DonorPetTeleportsToOwnerWhenItFallsBehind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();
        var map = await pair.CreateTestMap();

        EntityUid owner = default;
        EntityUid pet = default;

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var transform = server.System<SharedTransformSystem>();

            owner = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var ownerXform = entMan.GetComponent<TransformComponent>(owner);

            pet = entMan.SpawnEntity("DonorPetMushroom", map.GridCoords);
            var comp = entMan.EnsureComponent<DonorPetComponent>(pet);
            comp.Owner = owner;

            transform.SetCoordinates(pet, ownerXform.Coordinates.Offset(new Vector2(30, 0)));
        });

        await server.WaitRunTicks(60);

        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var ownerPos = entMan.GetComponent<TransformComponent>(owner).Coordinates.Position;
            var petPos = entMan.GetComponent<TransformComponent>(pet).Coordinates.Position;

            Assert.That((petPos - ownerPos).Length(), Is.LessThan(1.5f),
                "питомец должен телепортироваться к хозяину, если отстал");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DonorPetSpawnedWithoutOwnerIsNotCulled()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();
        var map = await pair.CreateTestMap();

        EntityUid pet = default;
        await server.WaitAssertion(() =>
        {
            pet = server.EntMan.SpawnEntity("DonorPetMushroom", map.GridCoords);
        });

        // The follow pass runs every 0.25 s; it must leave pets that were never attached to an owner alone.
        await server.WaitRunTicks(15);

        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(pet), Is.True,
                "питомец, заспавненный без владельца, не должен удаляться системой");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DonorPetGlitchesOutAndDisappearsOnDeath()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();
        var map = await pair.CreateTestMap();

        EntityUid pet = default;
        await server.WaitAssertion(() =>
        {
            pet = server.EntMan.SpawnEntity("DonorPetMushroom", map.GridCoords);
            server.System<MobStateSystem>().ChangeMobState(pet, MobState.Dead);

            Assert.That(server.EntMan.HasComponent<HologramVisualsComponent>(pet), Is.True,
                "смерть питомца должна включать голографический глитч");
        });

        await server.WaitRunTicks(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(pet), Is.True, "глитч должен успеть проиграться");
        });

        await server.WaitRunTicks(50);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.EntityExists(pet), Is.False, "после смерти питомец должен исчезнуть");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SlimePetsAndGoldfishJiggle()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitIdleAsync();

        var slimePets = 0;
        var plainPets = 0;
        await server.WaitAssertion(() =>
        {
            var entMan = server.EntMan;
            var choices = server.ProtoMan.EnumeratePrototypes<DonorPetPrototype>().ToList();
            foreach (var choice in choices)
            {
                var petId = choice.Pet.Id;
                var isSlime = petId.StartsWith("DonorPetSlime") || petId == "DonorPetGoldfish";
                var pet = entMan.Spawn(choice.Pet);
                var hasJiggle = entMan.TryGetComponent<JiggleComponent>(pet, out var jiggle);
                Assert.That(hasJiggle, Is.EqualTo(isSlime),
                    $"{petId}: Jiggle должен быть у всех слаймов и золотой рыбки и отсутствовать у остальных питомцев");
                if (isSlime)
                {
                    slimePets++;
                    Assert.That(jiggle!.Stiffness, Is.EqualTo(150f).Within(0.001f), petId);
                    Assert.That(jiggle.Damping, Is.EqualTo(4f).Within(0.001f), petId);
                    Assert.That(jiggle.Inertia, Is.EqualTo(6f).Within(0.001f), petId);
                    Assert.That(jiggle.Drag, Is.EqualTo(0.3f).Within(0.001f), petId);
                }
                else
                    plainPets++;

                entMan.DeleteEntity(pet);
            }
        });

        await pair.CleanReturnAsync();
        Assert.That(slimePets, Is.EqualTo(14), "13 слаймов и золотая рыбка должны быть в списке питомцев");
        Assert.That(plainPets, Is.GreaterThan(0), "остальные питомцы не должны получать Jiggle");
    }

    private static int CountPrototypeViews(Control control)
    {
        var count = control is EntityPrototypeView ? 1 : 0;
        foreach (var child in control.Children)
            count += CountPrototypeViews(child);

        return count;
    }

    private static void CollectPetViews(Control control, ref int views, ref int animated, ref int enlarged)
    {
        if (control is AnimatedPetView view)
        {
            views++;
            if (view.Stretch == SpriteView.StretchMode.Fill)
                enlarged++;
            if (view.Entity is { } entity
                && entity.Comp1.LayerData.Any(layer => layer.State == "moving" || layer.State == "snake-moving"))
            {
                animated++;
            }
        }

        foreach (var child in control.Children)
            CollectPetViews(child, ref views, ref animated, ref enlarged);
    }

    private static void CollectLabels(Control control, List<Label> labels)
    {
        if (control is Label label)
            labels.Add(label);

        foreach (var child in control.Children)
            CollectLabels(child, labels);
    }

    [Test]
    public async Task LobbyShopHasOneTabPerShop()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;

        var tabs = -1;
        var previews = 0;
        var bankIsTab = false;
        var bankTabTitle = string.Empty;
        var expectedBankTitle = string.Empty;
        await client.WaitAssertion(() =>
        {
            var ghost = client.System<GhostShopSystem>();
            var pets = client.System<DonorPetUiSystem>();

            using var window = new ShopWindow(ghost, pets, client.System<PayrollUiSystem>());
            var tabContainer = FindControl<TabContainer>(window.Contents);
            Assert.That(tabContainer, Is.Not.Null);
            tabs = tabContainer!.ChildCount;
            var balances = FindControl<PayrollBalancesWidget>(window.Contents);
            Assert.That(balances, Is.Not.Null);
            bankIsTab = tabs == 3 && object.ReferenceEquals(tabContainer.GetChild(2), balances);
            if (tabs > 2)
                bankTabTitle = tabContainer.GetActualTabTitle(2);
            expectedBankTitle = Loc.GetString("shop-tab-bank");
            previews = CountPrototypeViews(window.Contents);
            Assert.That(window.MinSize.Y, Is.LessThan(700), "окно магазина не должно быть слишком высоким");
            Assert.That(window.SetSize.Y, Is.LessThan(700), "окно магазина не должно быть слишком высоким");
        });

        await pair.CleanReturnAsync();

        Assert.That(tabs, Is.EqualTo(3), "в магазине должны быть вкладки призраков, питомцев и банка");
        Assert.That(bankIsTab, Is.True, "балансы должны быть страницей вкладки Банк, а не верхней панелью");
        Assert.That(bankTabTitle, Is.EqualTo(expectedBankTitle), "третья вкладка магазина должна называться Банк");
        Assert.That(previews, Is.GreaterThan(0), "во вкладке питомцев нет превью");
    }

    [Test]
    public async Task ShopCardsUseOneStyleAndShowNames()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        var ghostSystem = client.System<GhostShopSystem>();
        var petSystem = client.System<DonorPetUiSystem>();

        const string ghostName = "Обычный";
        var expectedPets = 0;
        var firstPetName = string.Empty;
        var ghostNameWidths = new List<float>();
        var petNameWidths = new List<float>();
        var ghostCardSize = Vector2.Zero;
        var petCardSizes = new List<Vector2>();
        var petCardCount = 0;
        var visibleDonorLabels = 0;
        var clippedLabels = new List<string>();
        var donorWordsInErrors = 0;

        GhostShopWindow ghostWindow = default!;
        DonorPetWindow petWindow = default!;

        await client.WaitAssertion(() =>
        {
            ghostWindow = new GhostShopWindow(ghostSystem);
            ghostWindow.UpdateState(new GhostShopStateEvent(
                100,
                new List<GhostThemeEntry>
                {
                    new("GhostThemeDefault", ghostName, "Обычный призрак", 0, 0, true, true, "Mobs/Ghosts/ghost_human.rsi", "animated"),
                    new("GhostThemePink", "Розовый", "Нежный розовый дух", 90, 0, false, false, "_Mini/Ghosts/pink_ghost_human.rsi", "animated"),
                },
                null,
                0));
            ghostWindow.OpenCentered();

            var prototypes = client.ProtoMan;
            var choices = prototypes.EnumeratePrototypes<DonorPetPrototype>()
                .OrderBy(choice => choice.Order)
                .ThenBy(choice => choice.ID)
                .ToList();
            expectedPets = choices.Count;
            firstPetName = Loc.GetString(choices[0].Name);
            var entries = choices.Select(choice => new DonorPetEntry(choice.ID, choice.Tier, false, false)).ToList();

            petWindow = new DonorPetWindow(petSystem, prototypes);
            petWindow.UpdateState(new DonorPetState(0, null, entries));
            petWindow.OpenCentered();
        });

        await client.WaitRunTicks(5);

        await client.WaitAssertion(() =>
        {
            var ghostLabels = new List<Label>();
            CollectLabels(ghostWindow.Contents, ghostLabels);
            ghostNameWidths = ghostLabels
                .Where(label => label.Text == ghostName && label.ClipText)
                .Select(label => label.Size.X)
                .ToList();

            var ghostCards = new List<PanelContainer>();
            CollectCards(ghostWindow.Contents, ghostCards);
            Assert.That(ghostCards, Is.Not.Empty, "в окне призраков не найдены карточки");
            ghostCardSize = ghostCards[0].MinSize;

            var petLabels = new List<Label>();
            CollectLabels(petWindow.Contents, petLabels);
            petNameWidths = petLabels
                .Where(label => label.Text == firstPetName && label.ClipText)
                .Select(label => label.Size.X)
                .ToList();
            visibleDonorLabels = petLabels.Count(label =>
                label.Visible &&
                (label.Text.Contains("донатер", StringComparison.OrdinalIgnoreCase) ||
                 label.Text.Contains("donor", StringComparison.OrdinalIgnoreCase)));
            donorWordsInErrors = new[]
            {
                Loc.GetString("donor-pet-error-no-donor"),
                Loc.GetString("donor-pet-description-none"),
            }.Count(text =>
                text.Contains("донатер", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("donor", StringComparison.OrdinalIgnoreCase));

            var petCards = new List<PanelContainer>();
            CollectCards(petWindow.Contents, petCards);
            Assert.That(petCards, Is.Not.Empty, "в окне питомцев не найдены карточки");
            petCardCount = petCards.Count;
            petCardSizes = petCards.Select(card => card.MinSize).Distinct().ToList();

            // Проверяем, что ни одно имя или требование не обрезается по ширине карточки/превью.
            foreach (var label in ghostLabels.Concat(petLabels).Where(label => label.ClipText && label.Text.Length > 0))
            {
                var wasClip = label.ClipText;
                var wasMax = label.MaxWidth;
                label.ClipText = false;
                label.MaxWidth = float.PositiveInfinity;
                label.Measure(new Vector2(1000, 500));
                if (label.DesiredSize.X > label.Size.X + 0.5f)
                    clippedLabels.Add($"{label.Text} ({label.DesiredSize.X:0.#} > {label.Size.X:0.#})");
                label.ClipText = wasClip;
                label.MaxWidth = wasMax;
            }

            ghostWindow.Close();
            ghostWindow.Dispose();
            petWindow.Close();
            petWindow.Dispose();
        });

        await pair.CleanReturnAsync();

        Assert.Multiple(() =>
        {
            Assert.That(ghostCardSize.X, Is.GreaterThanOrEqualTo(210f), "карточки призраков слишком узкие");
            Assert.That(ghostCardSize.Y, Is.InRange(200f, 300f), "карточки призраков должны быть компактными по высоте");
            Assert.That(petCardSizes, Is.EqualTo(new List<Vector2> { ghostCardSize }),
                "карточки питомцев должны быть того же размера и стиля, что и карточки призраков");
            Assert.That(petCardCount, Is.EqualTo(expectedPets), "в окне питомцев должны быть карточки всех питомцев");
            Assert.That(ghostNameWidths.Count, Is.GreaterThanOrEqualTo(2), "у призраков нет подписей в превью и на карточке");
            Assert.That(ghostNameWidths.All(width => width > 0f), Is.True, "названия призраков не видны");
            Assert.That(petNameWidths.Count, Is.GreaterThanOrEqualTo(2), "у питомцев нет подписей в превью и на карточке");
            Assert.That(petNameWidths.All(width => width > 0f), Is.True, "названия питомцев не видны");
            Assert.That(clippedLabels, Is.Empty, "подписи на карточках обрезаны: " + string.Join("; ", clippedLabels));
            Assert.That(visibleDonorLabels, Is.Zero, "надпись про питомцев для донатеров должна быть убрана");
            Assert.That(donorWordsInErrors, Is.Zero, "тексты про питомцев всё ещё упоминают донатеров");
        });
    }

    private static void CollectCards(Control control, List<PanelContainer> cards)
    {
        if (control is PanelContainer panel &&
            panel.MinSize == panel.MaxSize &&
            panel.MinSize.X >= 210f &&
            panel.MinSize.Y >= 200f)
        {
            cards.Add(panel);
        }

        foreach (var child in control.Children)
            CollectCards(child, cards);
    }

    private static T? FindControl<T>(Control control) where T : Control
    {
        if (control is T match)
            return match;

        foreach (var child in control.Children)
        {
            var found = FindControl<T>(child);
            if (found != null)
                return found;
        }

        return null;
    }
}
