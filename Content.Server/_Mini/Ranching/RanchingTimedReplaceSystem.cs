// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Hatches eggs: replaces the egg entity with a chick after a delay.
/// </summary>
public sealed partial class RanchingTimedReplaceSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TimedReplaceComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<TimedReplaceComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Active)
            return;

        ent.Comp.Active = true;
        ent.Comp.SpawnTime = _timing.CurTime + ent.Comp.Time + RandomVariance(ent.Comp);
    }

    private TimeSpan RandomVariance(TimedReplaceComponent comp)
    {
        if (comp.TimeVariance <= TimeSpan.Zero)
            return TimeSpan.Zero;

        return TimeSpan.FromSeconds(_random.NextFloat(0f, (float) comp.TimeVariance.TotalSeconds));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var toHatch = new List<(EntityUid Uid, EntProtoId Entity)>();

        var query = EntityQueryEnumerator<TimedReplaceComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!comp.Active || now < comp.SpawnTime)
                continue;

            toHatch.Add((uid, comp.Entity));
        }

        foreach (var (uid, entity) in toHatch)
        {
            var coords = Transform(uid).Coordinates;
            QueueDel(uid);
            SpawnAtPosition(entity, coords);
        }
    }
}
