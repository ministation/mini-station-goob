// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo.Components;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Random;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Polymorphs a chicken when it is given a certain amount of items.
/// </summary>
public sealed partial class PolymorphOnItemsGivenSystem : EntitySystem
{
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private AnimalAgeingSystem _ageing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PolymorphOnItemsGivenComponent, InteractUsingEvent>(OnInteract);
    }

    private void OnInteract(Entity<PolymorphOnItemsGivenComponent> ent, ref InteractUsingEvent args)
    {
        if (HasComp<CounterfeitComponent>(args.Used))
            return;

        if (_stack.GetCount(args.Used) < ent.Comp.Amount || !_whitelist.IsWhitelistPass(ent.Comp.Whitelist, args.Used))
            return;

        var entity = _random.Pick(ent.Comp.ReplacementEntities);
        _ageing.CopyAndReplaceEntity(entity, args.Target);
        _stack.ReduceCount(args.Used, ent.Comp.Amount);
        RemComp<PolymorphOnItemsGivenComponent>(args.Target);
    }
}
