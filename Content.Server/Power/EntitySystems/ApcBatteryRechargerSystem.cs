// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Power.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;

namespace Content.Server.Power.EntitySystems;

public sealed class ApcBatteryRechargerSystem : EntitySystem
{
    [Dependency] private readonly BatterySystem _battery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ApcBatteryRechargerComponent, PowerChangedEvent>(OnPowerChanged);
    }

    private void OnPowerChanged(Entity<ApcBatteryRechargerComponent> ent, ref PowerChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner) || !TryComp<BatterySelfRechargerComponent>(ent.Owner, out var recharger))
            return;

        var rate = args.Powered ? ent.Comp.RechargeRate : 0f;
        if (recharger.AutoRechargeRate == rate)
            return;

        recharger.AutoRechargeRate = rate;
        Dirty(ent.Owner, recharger);
        _battery.RefreshChargeRate(ent.Owner);
    }
}
