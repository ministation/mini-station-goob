// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server.NPC.HTN;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared.DoAfter;
using Content.Shared.Interaction;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Roosters sit on nearby eggs to fertilize them (and to start them hatching).
/// While a rooster is busy with an egg its AI is put on hold, so it does not wander off and cancel the action.
/// </summary>
public sealed partial class RanchingFertilizeSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private RanchingHappinessSystem _happiness = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    /// Original HTN root tasks of roosters that are currently sitting on an egg.
    /// </summary>
    private readonly Dictionary<EntityUid, HTNCompoundTask> _busy = new();

    private TimeSpan _nextScan;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TimedReplaceComponent, RanchingFertilizeDoAfterEvent>(OnFertilize);
        SubscribeLocalEvent<EggFertilizerComponent, ComponentShutdown>(OnRoosterShutdown);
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
            if (_busy.ContainsKey(uid))
                continue;

            foreach (var other in _lookup.GetEntitiesInRange(uid, 2f))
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
                    // The rooster's AI is paused while it sits, but tiny physics drift should not break it.
                    BreakOnMove = false,
                    BreakOnDamage = true,
                };

                if (!_doAfter.TryStartDoAfter(doAfter))
                {
                    EnsureComp<EggFertilizationTargetComponent>(other);
                    break;
                }

                HoldStill(uid);
                break;
            }
        }
    }

    /// <summary>
    /// Pauses the rooster's AI so it stays on the egg until the action finishes.
    /// </summary>
    private void HoldStill(EntityUid uid)
    {
        if (!TryComp<HTNComponent>(uid, out var htn) || htn.RootTask == null)
            return;

        _busy[uid] = htn.RootTask;
        htn.RootTask = new HTNCompoundTask { Task = "IdleCompound" };
        _htn.Replan(htn);
    }

    private void Release(EntityUid uid)
    {
        if (!_busy.Remove(uid, out var task))
            return;

        if (TryComp<HTNComponent>(uid, out var htn))
        {
            htn.RootTask = task;
            _htn.Replan(htn);
        }
    }

    private void OnRoosterShutdown(Entity<EggFertilizerComponent> ent, ref ComponentShutdown args)
    {
        _busy.Remove(ent.Owner);
    }

    private void OnFertilize(Entity<TimedReplaceComponent> ent, ref RanchingFertilizeDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
        {
            if (!TerminatingOrDeleted(ent.Owner))
                EnsureComp<EggFertilizationTargetComponent>(ent.Owner);

            Release(args.User);
            return;
        }

        var user = args.User;
        Release(user);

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
