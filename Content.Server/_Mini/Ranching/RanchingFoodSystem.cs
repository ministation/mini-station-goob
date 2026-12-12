// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Nutrition;
using Content.Shared.Tag;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Remembers what an animal ate and rewards it for eating its favourite food.
/// Also lets the glass chicken mirror eaten items.
/// </summary>
public sealed partial class RanchingFoodSystem : EntitySystem
{
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private RanchingHappinessSystem _happiness = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Raised on the animal that eats, so this also covers hand feeding (the player is not the eater here).
        SubscribeLocalEvent<HappinessComponent, IngestingEvent>(OnIngesting);
        SubscribeLocalEvent<SolutionContainerManagerComponent, FullyEatenEvent>(OnFullyEaten);
    }

    private void OnIngesting(Entity<HappinessComponent> ent, ref IngestingEvent args)
    {
        var eater = ent.Owner;
        var food = args.Food;

        if (!TryComp<MostRecentlyEatenFoodTagsComponent>(eater, out var eaten))
            return;

        TryComp<TagComponent>(food, out var foodTags);

        if (foodTags is not null)
        {
            foreach (var tag in foodTags.Tags)
            {
                eaten.Tag.Add(tag);
            }
        }

        if (MetaData(food).EntityPrototype is not { } proto)
            return;

        // Only the first bite of an item counts, otherwise multi-bite food would be a happiness printer.
        var firstBite = eaten.Food.Add(proto.ID);

        if (!firstBite || !TryComp<FavoriteFoodComponent>(eater, out var favorite))
            return;

        var likedByTag = favorite.Tag is not null && foodTags is not null && _tag.HasAnyTag(foodTags, favorite.Tag);
        var likedByProto = favorite.Food is not null && favorite.Food.Contains(proto.ID);

        if (!likedByTag && !likedByProto)
            return;

        _happiness.ChangeHappiness((eater, ent.Comp), favorite.Amount);
    }

    /// <summary>
    /// Glass chicken mirrors any item it eats: two copies of the food appear next to it.
    /// </summary>
    private void OnFullyEaten(Entity<SolutionContainerManagerComponent> food, ref FullyEatenEvent args)
    {
        var eater = args.User;

        if (!HasComp<ChickenChestComponent>(eater))
            return;

        if (MetaData(food.Owner).EntityPrototype is not { } proto)
            return;

        var coords = Transform(eater).Coordinates;
        SpawnAtPosition(proto.ID, coords);
        SpawnAtPosition(proto.ID, coords);
    }
}
