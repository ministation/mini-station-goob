// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Ingestion;
using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared._Mini.Ranching.Components;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Special chicken effects that are not tied to laying eggs.
/// </summary>
public sealed partial class SpecialEggsSystem : EntitySystem
{
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private EntityQuery<GlassChickenBlacklistComponent> _blacklistQuery = default!;

    [SubscribeLocalEvent]
    private void OnFullyAte(Entity<ChickenChestComponent> ent, ref AfterEatingEvent args)
    {
        var food = args.Food;

        // Prevent spawning anything if the food is blacklisted and has no replacement.
        if (_blacklistQuery.TryComp(food, out var blacklist) && blacklist.Replacement == null
            || Prototype(food)?.ID is not { } proto)
            return;

        if (blacklist?.Replacement is { } replacement)
            proto = replacement;

        var coords = Transform(ent).Coordinates;

        // Minecraft crazy craft chicken chest, if you know you know.
        SpawnAtPosition(proto, coords);
        SpawnAtPosition(proto, coords);
    }

    [SubscribeLocalEvent]
    private void OnInteract(Entity<PlateableChickenComponent> ent, ref InteractUsingEvent args)
    {
        if (!TryComp<PlateableChickenOreComponent>(args.Used, out var ore))
            return;

        EntityManager.AddComponents(ent.Owner, ore.Components);
        RemComp(ent, ent.Comp);

        if (_stack.GetCount(args.Used) > 0)
        {
            _stack.ReduceCount(args.Used, 1);
            return;
        }

        Del(args.Used);
    }
}
