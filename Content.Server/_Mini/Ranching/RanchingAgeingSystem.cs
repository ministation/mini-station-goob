// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Ages ranch animals up: chicks grow into hens/roosters, old animals die and may leave an egg behind.
/// </summary>
public sealed partial class RanchingAgeingSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private RanchingHappinessSystem _happiness = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AnimalAgeingComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<AnimalAgeingComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.NextAgeTime = _timing.CurTime + ent.Comp.AgeTime;

        // Every chicken lives a random 7..10 years.
        if (ent.Comp.DeathYearMin > 0 && ent.Comp.DeathYearMax >= ent.Comp.DeathYearMin)
            ent.Comp.DeathYear = _random.Next(ent.Comp.DeathYearMin, ent.Comp.DeathYearMax + 1);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var aged = new List<EntityUid>();

        var query = EntityQueryEnumerator<AnimalAgeingComponent>();
        while (query.MoveNext(out var uid, out var ageing))
        {
            if (now < ageing.NextAgeTime)
                continue;

            ageing.NextAgeTime += ageing.AgeTime;
            ageing.YearsOld++;
            aged.Add(uid);
        }

        foreach (var uid in aged)
        {
            if (!TryComp<AnimalAgeingComponent>(uid, out var ageing))
                continue;

            AgeUp(uid, ageing);
        }
    }

    private void AgeUp(EntityUid uid, AnimalAgeingComponent ageing)
    {
        if (ageing.YearsOld >= ageing.DeathYear && ageing.State == AnimalAgeState.Senior)
        {
            OldAgeDeath(uid);
            return;
        }

        if (ageing.YearsOld >= ageing.SeniorYear && ageing.State == AnimalAgeState.Adult)
        {
            ageing.State = AnimalAgeState.Senior;
            return;
        }

        if (ageing.YearsOld < ageing.AdultYear || ageing.State != AnimalAgeState.Baby)
            return;

        if (!TryComp<SpawnEntityOnAgeUpComponent>(uid, out var spawn) || spawn.EntToSpawn.Count == 0)
        {
            ageing.State = AnimalAgeState.Adult;
            return;
        }

        var proto = _random.Pick(spawn.EntToSpawn);
        var coords = Transform(uid).Coordinates;

        QueueDel(uid);
        SpawnAtPosition(proto, coords);
    }

    private void OldAgeDeath(EntityUid uid)
    {
        if (TryComp<SpawnEntityOnOldAgeDeathComponent>(uid, out var death))
        {
            var happiness = _happiness.GetHappiness(uid) ?? 0f;

            EntProtoId? toSpawn = null;

            if (happiness <= death.UnHappinessRequired)
                toSpawn = death.SadDeathEnt;
            else if (happiness >= death.HappinessRequired)
                toSpawn = death.HappyDeathEnt;

            if (toSpawn is { } proto)
                SpawnAtPosition(proto, Transform(uid).Coordinates);
        }

        QueueDel(uid);
    }
}
