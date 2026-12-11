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

        // IngestionSystem already owns EdibleComponent + FullyEatenEvent, so listen on the tag component instead:
        // the event is still raised on the eaten entity, and food is always tagged.
        SubscribeLocalEvent<TagComponent, FullyEatenEvent>(OnFullyEaten);
    }

    private void OnFullyEaten(Entity<TagComponent> food, ref FullyEatenEvent args)
    {
        var user = args.User;

        MirrorFood(food.Owner, user);

        if (!TryComp<MostRecentlyEatenFoodTagsComponent>(user, out var eaten))
            return;

        foreach (var tag in food.Comp.Tags)
        {
            eaten.Tag.Add(tag);
        }

        if (MetaData(food).EntityPrototype is { } proto)
            eaten.Food.Add(proto.ID);

        if (!TryComp<FavoriteFoodComponent>(user, out var favorite))
            return;

        var likedByTag = favorite.Tag is not null && _tag.HasAnyTag(food.Comp, favorite.Tag);
        var likedByProto = favorite.Food is not null &&
                           MetaData(food).EntityPrototype is { } foodProto &&
                           favorite.Food.Contains(foodProto.ID);

        if (!likedByTag && !likedByProto)
            return;

        _happiness.ChangeHappiness((user, EnsureComp<HappinessComponent>(user)), favorite.Amount);
    }

    /// <summary>
    /// Glass chicken mirrors any item it eats: two copies of the food appear next to it.
    /// </summary>
    private void MirrorFood(EntityUid food, EntityUid user)
    {
        if (!HasComp<ChickenChestComponent>(user))
            return;

        if (MetaData(food).EntityPrototype is not { } proto)
            return;

        var coords = Transform(user).Coordinates;
        SpawnAtPosition(proto.ID, coords);
        SpawnAtPosition(proto.ID, coords);
    }
}
