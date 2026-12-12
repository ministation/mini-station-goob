// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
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
/// While the window is open the data is refreshed every second, so food and egg status update live.
/// </summary>
public sealed partial class RanchScannerSystem : EntitySystem
{
    private const string TargetColor = "#8FD3FF";
    private const string EggColor = "#B6E3FF";

    /// <summary>
    /// How deep the evolution tree is shown (0 = direct evolutions only).
    /// </summary>
    private const int TreeDepth = 1;

    [Dependency] private RanchingEggLayerSystem _layers = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    /// Scanner entity -> the chicken it is watching right now.
    /// </summary>
    private readonly Dictionary<EntityUid, EntityUid> _watching = new();

    private TimeSpan _nextRefresh;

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
        _watching[args.Used] = ent.Owner;
        _nextRefresh = _timing.CurTime + TimeSpan.FromSeconds(1);
        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_watching.Count == 0)
            return;

        var now = _timing.CurTime;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + TimeSpan.FromSeconds(1);

        var stale = new List<EntityUid>();
        var refresh = new List<(EntityUid Scanner, EntityUid Target, HappinessComponent Happiness)>();

        foreach (var (scanner, target) in _watching)
        {
            if (!_ui.IsUiOpen(scanner, RanchScannerUiKey.Key) ||
                TerminatingOrDeleted(target) ||
                !TryComp<HappinessComponent>(target, out var happiness))
            {
                stale.Add(scanner);
                continue;
            }

            refresh.Add((scanner, target, happiness));
        }

        foreach (var scanner in stale)
        {
            _watching.Remove(scanner);
        }

        foreach (var (scanner, target, happiness) in refresh)
        {
            _ui.SetUiState(scanner, RanchScannerUiKey.Key, BuildState(target, happiness));
        }
    }

    private RanchScannerState BuildState(EntityUid chicken, HappinessComponent happiness)
    {
        var breed = MetaData(chicken).EntityPrototype is { } proto ? proto.Name : string.Empty;

        var foodNames = new List<string>();
        var foodColors = new List<string>();
        if (TryComp<MostRecentlyEatenFoodTagsComponent>(chicken, out var eaten) && eaten.Food.Count > 0)
        {
            foreach (var food in eaten.Food.OrderBy(f => f.Id))
            {
                if (!_proto.TryIndex(food, out EntityPrototype? foodProto))
                    continue;

                foodNames.Add(foodProto.Name);
                foodColors.Add(RanchingFoodColors.Colors.GetValueOrDefault(food.Id, RanchingFoodColors.Fallback));
            }
        }

        var egg = string.Empty;
        if (_layers.TryPreviewEgg(chicken, out var eggProto) && _proto.TryIndex(eggProto, out EntityPrototype? eggIndexed))
            egg = eggIndexed.Name;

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
            happiness.Value,
            happiness.Max,
            foodNames,
            foodColors,
            egg,
            years,
            stage,
            nextLay,
            BuildEvolutionTree(chicken));
    }

    /// <summary>
    /// The evolution tree of this chicken: what it turns into, and what those turn into.
    /// </summary>
    private List<string> BuildEvolutionTree(EntityUid chicken)
    {
        var lines = new List<string>();

        var protoId = MetaData(chicken).EntityPrototype?.ID;
        if (protoId is null)
            return lines;

        var visited = new HashSet<string> { protoId };
        AddEvolutions(protoId, 0, lines, visited);

        // Roosters do not lay eggs, they change what hatches from the egg they sit on.
        if (TryComp<EggFertilizerComponent>(chicken, out var fertilizer) &&
            fertilizer.SpecialReplacement is { } replacement &&
            _proto.TryIndex(replacement, out EntityPrototype? replacementProto))
        {
            var need = fertilizer.SpecialReplacementRequiredEgg is { } required &&
                       _proto.TryIndex(required, out EntityPrototype? requiredProto)
                ? $"[color={EggColor}]{requiredProto.Name}[/color]"
                : $"[color={EggColor}]{Loc.GetString("ranching-scan-any-egg")}[/color]";

            lines.Add($"\u2022 [color={TargetColor}]{replacementProto.Name}[/color] \u2014 {need}");
        }

        return lines;
    }

    private void AddEvolutions(string protoId, int depth, List<string> lines, HashSet<string> visited)
    {
        if (depth > TreeDepth)
            return;

        foreach (var recipe in _proto.EnumeratePrototypes<EggRecipePrototype>())
        {
            if (!recipe.RequiredChicken.Contains(protoId))
                continue;

            if (recipe.NoSpecialFoodRequiredChickens is not null &&
                recipe.NoSpecialFoodRequiredChickens.Contains(protoId))
            {
                continue;
            }

            if (recipe.FoodRequired is not { Count: > 0 })
                continue;

            if (HenFromEgg(recipe.Egg.Id) is not { } targetHen)
                continue;

            var foods = recipe.FoodRequired
                .Where(f => _proto.HasIndex<EntityPrototype>(f))
                .Select(f => $"[color={ColorFor(f.Id)}]{_proto.Index<EntityPrototype>(f).Name}[/color]");

            var indent = new string('\u00A0', depth * 3);
            var bullet = depth == 0 ? "\u2022" : "\u21B3";

            lines.Add($"{indent}{bullet} [color={TargetColor}]{_proto.Index<EntityPrototype>(targetHen).Name}[/color] \u2014 {string.Join(", ", foods)}");

            if (visited.Add(targetHen))
                AddEvolutions(targetHen, depth + 1, lines, visited);
        }
    }

    /// <summary>
    /// Colour of a food prototype name in the scanner, taken from its sprite.
    /// </summary>
    private static string ColorFor(string protoId)
    {
        return RanchingFoodColors.Colors.GetValueOrDefault(protoId, RanchingFoodColors.Fallback);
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
}
