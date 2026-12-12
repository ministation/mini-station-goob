// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Linq;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Lets hens lay eggs. The egg is picked from <see cref="EggRecipePrototype"/> based on the hen's breed,
/// its happiness and the last food it ate.
/// </summary>
public sealed partial class RanchingEggLayerSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private RanchingHappinessSystem _happiness = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RanchingEggLayerComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<RanchingEggLayerComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextLay = _timing.CurTime + NextCooldown(ent.Comp);
    }

    private TimeSpan NextCooldown(RanchingEggLayerComponent layer)
    {
        return TimeSpan.FromSeconds(_random.NextFloat(layer.EggLayCooldownMin, layer.EggLayCooldownMax));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<RanchingEggLayerComponent>();
        while (query.MoveNext(out var uid, out var layer))
        {
            if (now < layer.NextLay)
                continue;

            layer.NextLay = now + NextCooldown(layer);

            if (!TryLayEgg(uid, layer))
                continue;
        }
    }

    private bool TryLayEgg(EntityUid uid, RanchingEggLayerComponent layer)
    {
        if (!TryComp<MostRecentlyEatenFoodTagsComponent>(uid, out var eaten))
            return false;

        if (PickRecipe(uid, eaten) is not { } recipe)
            return false;

        LayEgg(uid, layer, recipe, eaten);
        return true;
    }

    /// <summary>
    /// What egg this hen would lay right now. Used by the ranch scanner.
    /// </summary>
    public bool TryPreviewEgg(EntityUid uid, out EntProtoId egg)
    {
        egg = default;

        if (!TryComp<MostRecentlyEatenFoodTagsComponent>(uid, out var eaten))
            return false;

        if (PickRecipe(uid, eaten) is not { } recipe)
            return false;

        egg = recipe.Egg;
        return true;
    }

    private EggRecipePrototype? PickRecipe(EntityUid uid, MostRecentlyEatenFoodTagsComponent eaten)
    {
        var happiness = _happiness.GetHappiness(uid);
        if (happiness is null)
            return null;

        var protoId = MetaData(uid).EntityPrototype?.ID;
        if (protoId is null)
            return null;

        var sortedRecipes = _proto.EnumeratePrototypes<EggRecipePrototype>()
            .OrderByDescending(p => p.ReagentsRequired is not null && p.ReagentsRequired.Count > 0)
            .ThenByDescending(p => HasFoodRequirement(p))
            .ThenByDescending(p => p.Weight)
            .ThenByDescending(p => p.HappinessRequired);

        foreach (var recipe in sortedRecipes)
        {
            var requiredHappiness = recipe.HappinessRequired;

            if (recipe.ChickensRequireDifferentHappiness is not null &&
                recipe.ChickensRequireDifferentHappiness.TryGetValue(protoId, out var overrideHappiness))
            {
                requiredHappiness = overrideHappiness;
            }

            if (happiness < requiredHappiness)
                continue;

            if (!recipe.RequiredChicken.Contains(protoId))
                continue;

            if (recipe.ReagentsRequired is not null && !HasRequiredReagent(uid, recipe))
                continue;

            if (recipe.FoodRequired is null && recipe.FoodTagsRequired is null)
                return recipe;

            var noFoodRequired = recipe.NoSpecialFoodRequiredChickens is not null &&
                                 recipe.NoSpecialFoodRequiredChickens.Contains(protoId);

            if (noFoodRequired)
                return recipe;

            var ateRequiredFood =
                (recipe.FoodRequired is not null && eaten.Food.Overlaps(recipe.FoodRequired)) ||
                (recipe.FoodTagsRequired is not null && eaten.Tag.Overlaps(recipe.FoodTagsRequired));

            if (ateRequiredFood)
                return recipe;
        }

        return null;
    }

    private static bool HasFoodRequirement(EggRecipePrototype recipe)
    {
        return (recipe.FoodRequired is { Count: > 0 }) || (recipe.FoodTagsRequired is { Count: > 0 });
    }

    private void LayEgg(EntityUid uid, RanchingEggLayerComponent layer, EggRecipePrototype recipe,
        MostRecentlyEatenFoodTagsComponent eaten)
    {
        SpawnAtPosition(recipe.Egg, Transform(uid).Coordinates);

        _audio.PlayPvs(layer.EggLaySound, uid);
        _popup.PopupEntity(Loc.GetString("ranching-lay-egg-user", ("target", uid)), uid, uid);
        _popup.PopupEntity(Loc.GetString("ranching-lay-egg-others", ("target", uid)), uid,
            Filter.PvsExcept(uid), true);

        eaten.Tag.Clear();
        eaten.Food.Clear();
    }

    private bool HasRequiredReagent(EntityUid uid, EggRecipePrototype recipe)
    {
        if (recipe.ReagentsRequired is null)
            return false;

        if (!_solution.TryGetSolution(uid, "bloodstream", out _, out var solution))
            return false;

        foreach (var (reagent, amount) in recipe.ReagentsRequired)
        {
            var total = 0f;
            foreach (var (id, quantity) in solution.Contents)
            {
                if (id.Prototype == reagent)
                    total += quantity.Float();
            }

            if (total < amount)
                return false;
        }

        return true;
    }
}
