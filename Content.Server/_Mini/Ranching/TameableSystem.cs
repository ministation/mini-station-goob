// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Interaction.Events;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared._Mini.Ranching.Components;
using Robust.Shared.Random;

namespace Content.Server._Mini.Ranching;

/// <summary>
/// Makes animals change their faction when petted enough.
/// </summary>
public sealed partial class TameableSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TameableComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<TameableComponent, InteractionSuccessEvent>(OnPet);
    }

    private void OnMapInit(Entity<TameableComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.PetsRequired = _random.Next(ent.Comp.MinPetsRequired, ent.Comp.MaxPetsRequired + 1);
        Dirty(ent);
    }

    private void OnPet(Entity<TameableComponent> ent, ref InteractionSuccessEvent args)
    {
        ent.Comp.Pets++;
        Dirty(ent);

        if (ent.Comp.Pets < ent.Comp.PetsRequired)
            return;

        if (ent.Comp.ClearFactions)
            _faction.ClearFactions(ent.Owner);

        _faction.AddFaction(ent.Owner, ent.Comp.Faction);

        _popup.PopupEntity(Loc.GetString("popup-successfully-tamed", ("entity", Name(ent.Owner))), ent.Owner, args.User, PopupType.Large);
        RemComp<TameableComponent>(ent.Owner);
    }
}
