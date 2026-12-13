// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Medical;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared._Mini.Ranching.Events;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Counts vomits of an animal, used for the cluwne chick.
/// </summary>
public sealed partial class VomitCounterSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<VomitCounterComponent, BeforeVomitEvent>(OnVomited);
        SubscribeLocalEvent<VomitCounterComponent, RanchingEggLayEvent>(OnEggLayed);
    }

    private void OnEggLayed(Entity<VomitCounterComponent> ent, ref RanchingEggLayEvent args)
    {
        ent.Comp.TimesVomited = 0;

        RemComp<VomitedEnoughMarkerComponent>(ent.Owner);
    }

    private void OnVomited(Entity<VomitCounterComponent> ent, ref BeforeVomitEvent args)
    {
        if (args.Cancelled)
            return;

        ent.Comp.TimesVomited++;

        if (ent.Comp.TimesVomited >= ent.Comp.NeededVomits)
            EnsureComp<VomitedEnoughMarkerComponent>(ent.Owner);
    }
}
