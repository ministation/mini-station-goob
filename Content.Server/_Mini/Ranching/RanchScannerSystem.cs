// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Marker for the handheld ranch scanner.
/// </summary>
[RegisterComponent]
public sealed partial class RanchScannerComponent : Component;

/// <summary>
/// Shows everything the ranch scanner knows about a chicken in a window, like the botanist plant analyzer does.
/// </summary>
public sealed partial class RanchScannerSystem : EntitySystem
{
    [Dependency] private RanchingEggLayerSystem _layers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HappinessComponent, InteractUsingEvent>(OnScan);
    }

    private void OnScan(Entity<HappinessComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<RanchScannerComponent>(args.Used))
            return;

        var state = BuildState(ent.Owner, ent.Comp);

        if (!_ui.TryOpenUi(args.Used, RanchScannerUiKey.Key, args.User))
        {
            _popup.PopupEntity(Loc.GetString("ranching-scan-window-failed"), ent.Owner, args.User);
            args.Handled = true;
            return;
        }

        _ui.SetUiState(args.Used, RanchScannerUiKey.Key, state);
        args.Handled = true;
    }

    private RanchScannerState BuildState(EntityUid chicken, HappinessComponent happiness)
    {
        var breed = MetaData(chicken).EntityPrototype is { } proto ? ProtoName(proto) : string.Empty;

        var food = string.Empty;
        if (TryComp<MostRecentlyEatenFoodTagsComponent>(chicken, out var eaten) && eaten.Food.Count > 0)
        {
            var foods = eaten.Food
                .Where(f => _proto.HasIndex<EntityPrototype>(f))
                .Select(f => ProtoName(_proto.Index<EntityPrototype>(f)));

            food = string.Join(", ", foods);
        }

        var egg = string.Empty;
        if (_layers.TryPreviewEgg(chicken, out var eggProto) && _proto.TryIndex(eggProto, out EntityPrototype? eggIndexed))
            egg = ProtoName(eggIndexed);

        var years = 0;
        var stage = "adult";
        if (TryComp<AnimalAgeingComponent>(chicken, out var ageing))
        {
            years = ageing.YearsOld;
            stage = ageing.State.ToString().ToLowerInvariant();
        }

        var nextLay = -1;
        if (TryComp<RanchingEggLayerComponent>(chicken, out var layer))
            nextLay = (int) Math.Max(0, (layer.NextLay - _timing.CurTime).TotalSeconds);

        return new RanchScannerState(
            GetNetEntity(chicken),
            Name(chicken),
            breed,
            _mobState.IsAlive(chicken),
            (int) happiness.Value,
            (int) happiness.Max,
            food,
            egg,
            years,
            stage,
            nextLay,
            BuildEvolutions(chicken));
    }

    /// <summary>
    /// "brown hen — tomato" lines: what this chicken can turn into and with what.
    /// </summary>
    private List<string> BuildEvolutions(EntityUid chicken)
    {
        var parts = new List<string>();

        var chickenProto = MetaData(chicken).EntityPrototype?.ID;
        if (chickenProto is null)
            return parts;

        foreach (var recipe in _proto.EnumeratePrototypes<EggRecipePrototype>())
        {
            if (!recipe.RequiredChicken.Contains(chickenProto))
                continue;

            if (recipe.NoSpecialFoodRequiredChickens is not null &&
                recipe.NoSpecialFoodRequiredChickens.Contains(chickenProto))
            {
                continue;
            }

            if (recipe.FoodRequired is not { Count: > 0 })
                continue;

            if (HenFromEgg(recipe.Egg.Id) is not { } targetHen)
                continue;

            var targetName = ProtoName(_proto.Index<EntityPrototype>(targetHen));
            var foods = recipe.FoodRequired
                .Where(f => _proto.HasIndex<EntityPrototype>(f))
                .Select(f => ProtoName(_proto.Index<EntityPrototype>(f)));

            parts.Add($"{targetName} — {string.Join(", ", foods)}");
        }

        // Roosters do not lay eggs, they change what hatches from the egg they sit on.
        if (TryComp<EggFertilizerComponent>(chicken, out var fertilizer) &&
            fertilizer.SpecialReplacement is { } replacement &&
            _proto.TryIndex(replacement, out EntityPrototype? replacementProto))
        {
            var need = fertilizer.SpecialReplacementRequiredEgg is { } required &&
                       _proto.TryIndex(required, out EntityPrototype? requiredProto)
                ? ProtoName(requiredProto)
                : Loc.GetString("ranching-scan-any-egg");

            parts.Add($"{ProtoName(replacementProto)} — {need}");
        }

        return parts;
    }

    /// <summary>
    /// Egg ids follow our breed naming: WhiteEgg -&gt; MobWhiteHen.
    /// </summary>
    private string? HenFromEgg(string eggId)
    {
        if (!eggId.EndsWith("Egg"))
            return null;

        var hen = "Mob" + eggId[..^"Egg".Length] + "Hen";
        return _proto.HasIndex<EntityPrototype>(hen) ? hen : null;
    }

    private static string ProtoName(EntityPrototype proto)
    {
        return proto.Name;
    }
}
