// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using System.Text;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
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

        var text = BuildReport(ent.Owner, ent.Comp);

        if (!_ui.TryOpenUi(args.Used, RanchScannerUiKey.Key, args.User))
        {
            _popup.PopupEntity(text, ent.Owner, args.User);
            args.Handled = true;
            return;
        }

        _ui.SetUiState(args.Used, RanchScannerUiKey.Key, new RanchScannerState(text));
        args.Handled = true;
    }

    private string BuildReport(EntityUid chicken, HappinessComponent happiness)
    {
        var sb = new StringBuilder();

        sb.Append(Loc.GetString("ranching-scan-header", ("target", chicken)));

        if (MetaData(chicken).EntityPrototype is { } proto)
            sb.Append('\n').Append(Loc.GetString("ranching-scan-breed", ("breed", ProtoName(proto))));

        sb.Append('\n').Append(Loc.GetString("ranching-scan-happiness", ("value", (int) happiness.Value)));

        if (TryComp<MostRecentlyEatenFoodTagsComponent>(chicken, out var eaten) && eaten.Food.Count > 0)
        {
            var foods = eaten.Food
                .Where(f => _proto.HasIndex<EntityPrototype>(f))
                .Select(f => ProtoName(_proto.Index<EntityPrototype>(f)));

            sb.Append('\n').Append(Loc.GetString("ranching-scan-food", ("food", string.Join(", ", foods))));
        }
        else
        {
            sb.Append('\n').Append(Loc.GetString("ranching-scan-no-food"));
        }

        if (_layers.TryPreviewEgg(chicken, out var egg) && _proto.TryIndex(egg, out EntityPrototype? eggProto))
            sb.Append('\n').Append(Loc.GetString("ranching-scan-egg", ("egg", ProtoName(eggProto))));
        else
            sb.Append('\n').Append(Loc.GetString("ranching-scan-no-egg"));

        if (TryComp<AnimalAgeingComponent>(chicken, out var ageing))
        {
            sb.Append('\n').Append(Loc.GetString("ranching-scan-age",
                ("years", ageing.YearsOld),
                ("stage", Loc.GetString("ranching-scan-stage-" + ageing.State.ToString().ToLowerInvariant()))));
        }

        if (TryComp<RanchingEggLayerComponent>(chicken, out var layer))
        {
            var left = (int) Math.Max(0, (layer.NextLay - _timing.CurTime).TotalSeconds);
            sb.Append('\n').Append(Loc.GetString("ranching-scan-next-lay", ("seconds", left)));
        }

        var evolution = BuildEvolutions(chicken);
        if (evolution.Length > 0)
            sb.Append('\n').Append(evolution);

        return sb.ToString();
    }

    /// <summary>
    /// "Evolution: brown hen вЂ” tomato; silkie hen вЂ” apple" вЂ” what this chicken can turn into and with what food.
    /// </summary>
    private string BuildEvolutions(EntityUid chicken)
    {
        var chickenProto = MetaData(chicken).EntityPrototype?.ID;
        if (chickenProto is null)
            return string.Empty;

        var parts = new List<string>();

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

            parts.Add($"{targetName} вЂ” {string.Join(", ", foods)}");
        }

        // Roosters do not lay eggs, they change what hatches from an egg they sit on.
        if (TryComp<EggFertilizerComponent>(chicken, out var fertilizer) &&
            fertilizer.SpecialReplacement is { } replacement &&
            _proto.TryIndex(replacement, out EntityPrototype? replacementProto))
        {
            var need = fertilizer.SpecialReplacementRequiredEgg is { } required &&
                       _proto.TryIndex(required, out EntityPrototype? requiredProto)
                ? ProtoName(requiredProto)
                : Loc.GetString("ranching-scan-any-egg");

            parts.Add($"{ProtoName(replacementProto)} вЂ” {need}");
        }

        if (parts.Count == 0)
            return string.Empty;

        return Loc.GetString("ranching-scan-evolutions", ("list", string.Join("; ", parts)));
    }

    /// <summary>
    /// Egg ids follow the breed naming: WhiteEgg -&gt; MobWhiteHen.
    /// </summary>
    private string? HenFromEgg(string eggId)
    {
        if (!eggId.EndsWith("Egg"))
            return null;

        var hen = "Mob" + eggId[..^"Egg".Length] + "Hen";
        return _proto.HasIndex<EntityPrototype>(hen) ? hen : null;
    }

    private string ProtoName(EntityPrototype proto)
    {
        return proto.Name;
    }
}
