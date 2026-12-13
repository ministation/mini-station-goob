// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.InternalResources.Components;
using Content.Goobstation.Shared.InternalResources.EntitySystems;
using Content.Shared.Nutrition;
using Content.Shared.Tag;
using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Keeps track of what chickens eat and gives them happiness for their favourite food.
/// </summary>
public sealed partial class RanchingFoodSystem : EntitySystem
{
    [Dependency] private SharedInternalResourcesSystem _internalResources = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private TagSystem _tag = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FavoriteFoodComponent, IngestingEvent>(OnFavoriteEaten);
        SubscribeLocalEvent<MostRecentlyEatenFoodTagsComponent, IngestingEvent>(OnFoodIngested);
    }

    private void OnFavoriteEaten(Entity<FavoriteFoodComponent> ent, ref IngestingEvent args)
    {
        if (!TryComp<HappinessComponent>(ent.Owner, out var happiness))
            return;

        if (_tag.HasAnyTag(args.Food, ent.Comp.Tag))
            AddHappiness((ent.Owner, happiness), ent.Comp.Amount);
    }

    private void OnFoodIngested(Entity<MostRecentlyEatenFoodTagsComponent> ent, ref IngestingEvent args)
    {
        if (!TryComp<TagComponent>(args.Food, out var tags))
            return;

        foreach (var tag in tags.Tags)
        {
            ent.Comp.Tag.Add(tag);
        }
    }

    public void AddHappiness(Entity<HappinessComponent> ent, int amount)
    {
        if (!TryComp<InternalResourcesComponent>(ent, out var internalResources))
            return;

        var happinessResource = _proto.Index(ent.Comp.HappinessResource);

        foreach (var type in internalResources.CurrentInternalResources)
        {
            if (type.InternalResourcesType == happinessResource)
                _internalResources.TryUpdateResourcesAmount(ent.Owner, type, amount);
        }
    }
}
