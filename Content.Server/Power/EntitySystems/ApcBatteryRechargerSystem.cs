// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Power.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Robust.Shared.GameObjects;

namespace Content.Server.Power.EntitySystems;

public sealed class ApcBatteryRechargerSystem : EntitySystem
{
    [Dependency] private readonly BatterySystem _battery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ApcBatteryRechargerComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ApcBatteryRechargerComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnStartup(Entity<ApcBatteryRechargerComponent> ent, ref ComponentStartup args)
    {
        // Recalled grids load with mapInit: true; never trust a saved AutoRechargeRate.
        if (TerminatingOrDeleted(ent.Owner) || !TryComp<BatterySelfRechargerComponent>(ent.Owner, out var recharger))
            return;

        var powered = TryComp<ApcPowerReceiverComponent>(ent.Owner, out var receiver) && receiver.Powered;
        SetRechargeRate(ent.Owner, ent.Comp, recharger, powered);
    }

    private void OnPowerChanged(Entity<ApcBatteryRechargerComponent> ent, ref PowerChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !TryComp<BatterySelfRechargerComponent>(ent.Owner, out var recharger))
            return;

        SetRechargeRate(ent.Owner, ent.Comp, recharger, args.Powered);
    }

    private void SetRechargeRate(EntityUid uid, ApcBatteryRechargerComponent comp, BatterySelfRechargerComponent recharger, bool powered)
    {
        var rate = powered ? comp.RechargeRate : 0f;
        if (recharger.AutoRechargeRate == rate)
            return;

        recharger.AutoRechargeRate = rate;
        Dirty(uid, recharger);
        _battery.RefreshChargeRate(uid);
    }
}