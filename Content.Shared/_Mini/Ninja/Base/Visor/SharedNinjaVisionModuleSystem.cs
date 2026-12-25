// SPDX-FileCopyrightText: 2026 tgstation
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;

namespace Content.Shared._Mini.Ninja.Base.Visor;

public abstract partial class SharedNinjaVisionModuleSystem : EntitySystem
{
    [Dependency] protected readonly SharedActionsSystem Actions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<NinjaVisionModuleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<NinjaVisionModuleComponent, GetItemActionsEvent>(OnGetItemActions);
    }

    private void OnMapInit(Entity<NinjaVisionModuleComponent> ent, ref MapInitEvent args)
    {
        Actions.AddAction(ent.Owner, ref ent.Comp.CycleActionEntity, ent.Comp.CycleAction);
        Dirty(ent);
    }

    private void OnGetItemActions(Entity<NinjaVisionModuleComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.InHands)
            return;

        args.AddAction(ent.Comp.CycleActionEntity);
    }
}
