// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.InternalResources.Events;
using Content.Server.NPC.HTN;
using Content.Shared.Tag;
using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Handles happiness thresholds that switch NPC behaviour and make crowded chickens unhappy.
/// </summary>
public sealed partial class HappinessSystem : EntitySystem
{
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private SharedHappinessSystem _happiness = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<HostileWhenUnhappyComponent, InternalResourcesAmountChangedEvent>(OnHappinessChangedHostile);
        SubscribeLocalEvent<UnhappyWhenCrowdedComponent, MapInitEvent>(OnMapInit);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<UnhappyWhenCrowdedComponent>();
        while (query.MoveNext(out var uid, out var crowded))
        {
            if (_timing.CurTime < crowded.NextUpdate)
                continue;

            var inRange = _lookup.GetEntitiesInRange(uid, crowded.Range);

            var count = 0;

            foreach (var entity in inRange)
            {
                if (!_tag.HasTag(entity, crowded.Tag))
                    continue;

                count++;
            }

            crowded.NextUpdate = _timing.CurTime + crowded.UpdateFrequency;

            if (count < crowded.MinEntities)
                continue;

            if (!TryComp<HappinessComponent>(uid, out var happiness))
                continue;

            _happiness.ChangeHappiness((uid, happiness), crowded.HappinessToDecrease);
        }
    }

    private void OnMapInit(Entity<UnhappyWhenCrowdedComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.UpdateFrequency;
    }

    private void OnHappinessChangedHostile(Entity<HostileWhenUnhappyComponent> ent, ref InternalResourcesAmountChangedEvent args)
    {
        if (!TryComp<HTNComponent>(ent.Owner, out var htn)
            || htn.RootTask == ent.Comp.UnhappyTask && args.NewAmount < ent.Comp.HappinessRequired
            || htn.RootTask == ent.Comp.HappyTask && args.NewAmount > ent.Comp.HappinessRequired)
            return;

        if (args.NewAmount < ent.Comp.HappinessRequired)
            htn.RootTask = ent.Comp.UnhappyTask;

        if (args.NewAmount > ent.Comp.HappinessRequired)
            htn.RootTask = ent.Comp.HappyTask;

        _htn.Replan(htn);
    }
}
