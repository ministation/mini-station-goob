// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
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

        // IngestionSystem already owns EdibleComponent + these events, so listen on the tag component instead:
        // the events are still raised on the eaten entity, and food is always tagged.
        SubscribeLocalEvent<TagComponent, IngestedEvent>(OnIngested);
        SubscribeLocalEvent<TagComponent, FullyEatenEvent>(OnFullyEaten);
    }

    /// <summary>
    /// Every bite counts: this also covers force feeding, where the player uses the food on the animal.
    /// </summary>
    private void OnIngested(Entity<TagComponent> food, ref IngestedEvent args)
    {
        var eater = args.Target;

        if (!TryComp<MostRecentlyEatenFoodTagsComponent>(eater, out var eaten))
            return;

        foreach (var tag in food.Comp.Tags)
        {
            eaten.Tag.Add(tag);
        }

        if (MetaData(food.Owner).EntityPrototype is not { } proto)
            return;

        // Only reward the first bite of a food item, otherwise multi-bite food would be a happiness printer.
        var firstBite = eaten.Food.Add(proto.ID);

        if (!firstBite || !TryComp<FavoriteFoodComponent>(eater, out var favorite))
            return;

        var likedByTag = favorite.Tag is not null && _tag.HasAnyTag(food.Comp, favorite.Tag);
        var likedByProto = favorite.Food is not null && favorite.Food.Contains(proto.ID);

        if (!likedByTag && !likedByProto)
            return;

        _happiness.ChangeHappiness((eater, EnsureComp<HappinessComponent>(eater)), favorite.Amount);
    }

    /// <summary>
    /// Glass chicken mirrors any item it eats: two copies of the food appear next to it.
    /// </summary>
    private void OnFullyEaten(Entity<TagComponent> food, ref FullyEatenEvent args)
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
