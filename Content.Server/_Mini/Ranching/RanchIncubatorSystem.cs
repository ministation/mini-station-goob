// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Incubator: an egg placed inside hatches faster than on the floor.
/// </summary>
[RegisterComponent]
public sealed partial class RanchIncubatorComponent : Component
{
    /// <summary>
    /// What will hatch. Null when the incubator is empty.
    /// </summary>
    [DataField]
    public EntProtoId? Chick;

    [DataField]
    public TimeSpan HatchAt;

    /// <summary>
    /// Hatch time multiplier, 0.5 means twice as fast.
    /// </summary>
    [DataField]
    public float SpeedMultiplier = 0.5f;
}

public sealed partial class RanchIncubatorSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RanchIncubatorComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<RanchIncubatorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<TimedReplaceComponent>(args.Used, out var egg))
            return;

        if (ent.Comp.Chick is not null)
        {
            _popup.PopupEntity(Loc.GetString("ranching-incubator-busy"), ent.Owner, args.User);
            args.Handled = true;
            return;
        }

        var baseTime = egg.Time;
        if (egg.TimeVariance > TimeSpan.Zero)
            baseTime += TimeSpan.FromSeconds(_random.NextFloat(0f, (float) egg.TimeVariance.TotalSeconds));

        var hatchTime = TimeSpan.FromSeconds(baseTime.TotalSeconds * ent.Comp.SpeedMultiplier);

        ent.Comp.Chick = egg.Entity;
        ent.Comp.HatchAt = _timing.CurTime + hatchTime;

        _popup.PopupEntity(Loc.GetString("ranching-incubator-placed", ("seconds", (int) hatchTime.TotalSeconds)),
            ent.Owner, args.User);

        QueueDel(args.Used);
        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var toHatch = new List<(EntityUid Uid, EntProtoId Chick)>();

        var query = EntityQueryEnumerator<RanchIncubatorComponent>();
        while (query.MoveNext(out var uid, out var incubator))
        {
            if (incubator.Chick is not { } chick || now < incubator.HatchAt)
                continue;

            toHatch.Add((uid, chick));
        }

        foreach (var (uid, chick) in toHatch)
        {
            if (!TryComp<RanchIncubatorComponent>(uid, out var incubator))
                continue;

            incubator.Chick = null;
            SpawnAtPosition(chick, Transform(uid).Coordinates);
            _popup.PopupEntity(Loc.GetString("ranching-incubator-hatched"), uid, uid);
        }
    }
}
