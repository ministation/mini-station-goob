// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0


using Content.Shared._Mini.Ranching.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Handles animal happiness: passive decay, petting, taking damage and overcrowding.
/// Ported from Trauma-Station ranching and rewritten for the Goobstation codebase.
/// </summary>
public sealed partial class RanchingHappinessSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HappinessComponent, InteractHandEvent>(OnPet);
        SubscribeLocalEvent<HappinessComponent, DamageChangedEvent>(OnDamaged);
    }

    private void OnPet(Entity<HappinessComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || args.User == ent.Owner)
            return;

        ChangeHappiness(ent, ent.Comp.PetIncrease);
        _popup.PopupEntity(Loc.GetString("ranching-pet-popup", ("target", ent.Owner)), ent.Owner, args.User);
        args.Handled = true;
    }

    private void OnDamaged(Entity<HappinessComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.Origin is null || args.Origin == ent.Owner)
            return;

        ChangeHappiness(ent, ent.Comp.DamageDecrease);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<HappinessComponent>();
        while (query.MoveNext(out var uid, out var happiness))
        {
            happiness.Value = Math.Clamp(happiness.Value + happiness.DecayPerSecond * frameTime, -1000f, happiness.Max);

            if (!TryComp<UnhappyWhenCrowdedComponent>(uid, out var crowded))
                continue;

            if (now < crowded.NextUpdate)
                continue;

            crowded.NextUpdate = now + crowded.UpdateFrequency;

            var count = 0;
            foreach (var other in _lookup.GetEntitiesInRange(uid, crowded.Range))
            {
                if (_tag.HasTag(other, crowded.Tag))
                    count++;
            }

            if (count >= crowded.MinEntities)
                ChangeHappiness((uid, happiness), crowded.HappinessToDecrease);
        }
    }

    public float? GetHappiness(EntityUid uid)
    {
        return TryComp<HappinessComponent>(uid, out var happiness) ? happiness.Value : null;
    }

    public void SetHappiness(EntityUid uid, float value, HappinessComponent? happiness = null)
    {
        if (!Resolve(uid, ref happiness))
            return;

        happiness.Value = Math.Clamp(value, -1000f, happiness.Max);
    }

    public void ChangeHappiness(Entity<HappinessComponent> ent, float amount)
    {
        ent.Comp.Value = Math.Clamp(ent.Comp.Value + amount, -1000f, ent.Comp.Max);
    }
}
