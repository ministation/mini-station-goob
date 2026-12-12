// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Polymorph.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Mobs.Systems;
using Content.Shared.Polymorph;
using Content.Shared.Chat;
using Content.Shared.Traits.Assorted;
using Content.Shared._Mini.Ranching;
using Content.Shared._Mini.Ranching.Components;
using Content.Shared._Mini.Ranching.Events;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Ages chickens up, applies old age death and handles the components that react to ageing.
/// </summary>
public sealed partial class AnimalAgeingSystem : EntitySystem
{
    [Dependency] private SharedSuicideSystem _suicide = default!;
    [Dependency] private SharedHappinessSystem _happiness = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PolymorphSystem _polymorph = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    public ProtoId<PolymorphPrototype> Polymorph = "ChickenRanchMorph";
    public ProtoId<DamageTypePrototype> Cellular = "Cellular";

    private List<Entity<AnimalAgeingComponent>> toAgeUp = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AnimalAgeingComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<AnimalAgeingComponent, AddAgeToMobEvent>(OnAddAge);
        SubscribeLocalEvent<AnimalAgeingComponent, ChangeMobAgeStateEvent>(OnChangeState);
        SubscribeLocalEvent<AnimalAgeingComponent, OldAgeDeathEvent>(OnOldAgeDeath);
        SubscribeLocalEvent<AnimalAgeingComponent, ExaminedEvent>(OnExamine);

        SubscribeLocalEvent<SpawnEntityOnAgeUpComponent, ChangeMobAgeStateEvent>(OnStateChangedAgeSpawn);
        SubscribeLocalEvent<SpawnEntityOnOldAgeDeathComponent, OldAgeDeathEvent>(OnOldAgeDeathSpawn);

        SubscribeLocalEvent<AgelessComponent, AddAgeToMobAttemptEvent>(OnAddAgeAttempt);
        SubscribeLocalEvent<AgelessComponent, ChangeMobAgeStateAttemptEvent>(OnChangeStateAttempt);
    }

    private void OnMapInit(Entity<AnimalAgeingComponent> ent, ref MapInitEvent args)
    {
        // Keep the upstream real time lifespan, but show a nice number of years.
        var years = _random.Next(ent.Comp.MinLifespanYears, ent.Comp.MaxLifespanYears + 1);
        if (years > 0)
        {
            ent.Comp.DeathYear = years;
            ent.Comp.AgeTime = TimeSpan.FromSeconds(ent.Comp.Lifespan.TotalSeconds / years);
            ent.Comp.AdultHoodYear = Math.Max(1, (int) MathF.Round(years * 3f / 40f));
            ent.Comp.SeniorHoodYear = Math.Max(ent.Comp.AdultHoodYear + 1, (int) MathF.Round(years * 35f / 40f));
        }

        ent.Comp.NextAgeTime = _timing.CurTime + ent.Comp.AgeTime;
    }

    private void OnChangeStateAttempt(Entity<AgelessComponent> ent, ref ChangeMobAgeStateAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnAddAgeAttempt(Entity<AgelessComponent> ent, ref AddAgeToMobAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnOldAgeDeathSpawn(Entity<SpawnEntityOnOldAgeDeathComponent> ent, ref OldAgeDeathEvent args)
    {
        if (!TryComp<HappinessComponent>(ent.Owner, out var happy))
            return;

        var happiness = _happiness.GetHappiness((ent.Owner, happy));

        if (happiness == null)
            return;

        EntProtoId entity;

        if (happiness <= ent.Comp.UnHappinessRequired)
            entity = ent.Comp.SadDeathEnt;
        else if (happiness >= ent.Comp.HappinessRequired)
            entity = ent.Comp.HappyDeathEnt;
        else
            return;

        SpawnAtPosition(entity, Transform(ent.Owner).Coordinates);
    }

    private void OnOldAgeDeath(Entity<AnimalAgeingComponent> ent, ref OldAgeDeathEvent args)
    {
        if (!TryComp<DamageableComponent>(ent.Owner, out var damageable))
            return;

        _suicide.ApplyLethalDamage((ent.Owner, damageable), Cellular);

        EnsureComp<UnrevivableComponent>(ent.Owner);
        RemComp(ent, ent.Comp);
    }

    private void OnStateChangedAgeSpawn(Entity<SpawnEntityOnAgeUpComponent> ent, ref ChangeMobAgeStateEvent args)
    {
        if (!TryComp<AnimalAgeingComponent>(ent.Owner, out var animalAgeing))
            return;

        if (animalAgeing.CurrentAgeState != ent.Comp.AgeToChangeAt)
            return;

        var entToSpawn = _random.Pick(ent.Comp.EntToSpawn);

        CopyAndReplaceEntity(entToSpawn, ent.Owner);
    }

    private void OnExamine(Entity<AnimalAgeingComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("age-markup-" + ent.Comp.CurrentAgeState.ToString().ToLowerInvariant()));
    }

    private void OnChangeState(Entity<AnimalAgeingComponent> ent, ref ChangeMobAgeStateEvent args)
    {
        ent.Comp.CurrentAgeState = args.NewState;
        Dirty(ent);
    }

    private void OnAddAge(Entity<AnimalAgeingComponent> ent, ref AddAgeToMobEvent args)
    {
        ent.Comp.YearsOld += args.Years;

        var yearsOld = ent.Comp.YearsOld;

        var attemptEv = new ChangeMobAgeStateAttemptEvent
        {
            Mob = ent,
            NewState = ent.Comp.CurrentAgeState,
        };

        if (yearsOld >= ent.Comp.AdultHoodYear && ent.Comp.CurrentAgeState == AnimalAgeState.Baby)
            attemptEv.NewState = AnimalAgeState.Adult;

        if (yearsOld >= ent.Comp.SeniorHoodYear && ent.Comp.CurrentAgeState == AnimalAgeState.Adult)
            attemptEv.NewState = AnimalAgeState.Senior;

        if (yearsOld >= ent.Comp.DeathYear && ent.Comp.CurrentAgeState == AnimalAgeState.Senior)
        {
            var attemptDeathEv = new OldAgeDeathAttemptEvent(ent);
            RaiseLocalEvent(ent.Owner, ref attemptDeathEv);

            if (attemptDeathEv.Cancelled)
                return;

            var deathEv = new OldAgeDeathEvent(ent);
            RaiseLocalEvent(ent.Owner, ref deathEv);
        }

        Dirty(ent);
        if (attemptEv.NewState != ent.Comp.CurrentAgeState)
        {
            RaiseLocalEvent(ent.Owner, ref attemptEv);

            if (attemptEv.Cancelled)
                return;

            var ev = new ChangeMobAgeStateEvent(ent, attemptEv.NewState);
            RaiseLocalEvent(ent.Owner, ref ev);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        toAgeUp.Clear();

        var query = EntityQueryEnumerator<AnimalAgeingComponent>();
        while (query.MoveNext(out var uid, out var ageComp))
        {
            if (_mobState.IsDead(uid) || _mobState.IsCritical(uid))
                continue;

            if (_timing.CurTime < ageComp.NextAgeTime)
                continue;

            ageComp.NextAgeTime += ageComp.AgeTime;

            toAgeUp.Add((uid, ageComp));
        }

        foreach (var (uid, ageing) in toAgeUp)
        {
            AttemptAddAgeToMob((uid, ageing));
        }
    }

    public void AttemptAddAgeToMob(Entity<AnimalAgeingComponent> ent)
    {
        var attemptEv = new AddAgeToMobAttemptEvent(ent, ent.Comp.YearsPerUpdate);
        RaiseLocalEvent(ent.Owner, ref attemptEv);

        if (attemptEv.Cancelled)
            return;

        var ev = new AddAgeToMobEvent(ent, attemptEv.Years);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    #region Helpers

    /// <summary>
    /// Polymorphs the entity into the given prototype, keeping the polymorph config.
    /// </summary>
    public void CopyAndReplaceEntity(EntProtoId entToSpawn, EntityUid uid)
    {
        if (!_proto.TryIndex(Polymorph, out var proto))
            return;

        var poly = proto.Configuration;
        poly.Entity = entToSpawn;

        _polymorph.PolymorphEntity(uid, poly);
    }

    #endregion
}
