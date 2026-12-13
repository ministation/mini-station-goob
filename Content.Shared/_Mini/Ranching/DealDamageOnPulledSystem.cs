// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared._Mini.Ranching.Components;

namespace Content.Shared._Mini.Ranching;

/// <summary>
/// This handles gibing stuff when its pulled
/// </summary>
public sealed partial class DealDamageOnPulledSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;

    [SubscribeLocalEvent]
    private void OnPullStarted(Entity<DealDamageOnPulledComponent> ent, ref PullStartedMessage args)
    {
        if (ent.Owner == args.PulledUid)
            _damageable.ChangeDamage(ent.Owner, ent.Comp.Damage, origin: args.PullerUid);
    }
}
