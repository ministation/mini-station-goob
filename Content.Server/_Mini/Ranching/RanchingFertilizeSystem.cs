// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared._Mini.Ranching.Components;
using Content.Shared._Mini.Ranching;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Roosters sit on nearby eggs to fertilize them (and to start them hatching).
/// </summary>
public sealed partial class RanchingFertilizeSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private RanchingHappinessSystem _happiness = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    private TimeSpan _nextScan;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TimedReplaceComponent, RanchingFertilizeDoAfterEvent>(OnFertilize);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        if (now < _nextScan)
            return;

        _nextScan = now + TimeSpan.FromSeconds(1);

        var query = EntityQueryEnumerator<EggFertilizerComponent>();
        while (query.MoveNext(out var uid, out var fertilizer))
        {
            foreach (var other in _lookup.GetEntitiesInRange(uid, 1.5f))
            {
                if (!HasComp<EggFertilizationTargetComponent>(other))
                    continue;

                if (!TryComp<TimedReplaceComponent>(other, out _))
                    continue;

                // Claim the egg so two roosters do not fight over it.
                RemComp<EggFertilizationTargetComponent>(other);

                var doAfter = new DoAfterArgs(EntityManager, uid, fertilizer.DoAfter,
                    new RanchingFertilizeDoAfterEvent(), other, other)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                };

                _doAfter.TryStartDoAfter(doAfter);
                break;
            }
        }
    }

    private void OnFertilize(Entity<TimedReplaceComponent> ent, ref RanchingFertilizeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
        {
            EnsureComp<EggFertilizationTargetComponent>(ent.Owner);
            return;
        }

        var user = args.User;

        if (!TryComp<EggFertilizerComponent>(user, out var fertilizer))
            return;

        var eggProto = MetaData(ent.Owner).EntityPrototype?.ID;

        if (fertilizer.SpecialReplacement is { } replacement &&
            (fertilizer.SpecialReplacementRequiredEgg is null ||
             fertilizer.SpecialReplacementRequiredEgg.Value.Id == eggProto))
        {
            ent.Comp.Entity = replacement;
        }

        ent.Comp.Active = true;
        var variance = ent.Comp.TimeVariance > TimeSpan.Zero
            ? TimeSpan.FromSeconds(_random.NextFloat(0f, (float) ent.Comp.TimeVariance.TotalSeconds))
            : TimeSpan.Zero;
        ent.Comp.SpawnTime = _timing.CurTime + ent.Comp.Time + variance;

        if (TryComp<HappinessComponent>(user, out var happiness))
            _happiness.ChangeHappiness((user, happiness), 0f);

        args.Handled = true;
    }
}
