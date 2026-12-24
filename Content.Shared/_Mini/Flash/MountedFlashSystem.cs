// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Flash;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Trigger;
using Robust.Shared.GameObjects;
using Robust.Shared.Timing;

namespace Content.Shared._Mini.Flash;

public sealed class MountedFlashSystem : EntitySystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedPowerReceiverSystem _power = default!;
    [Dependency] private readonly SharedPointLightSystem _light = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MountedFlashComponent, AttemptTriggerEvent>(OnAttemptTrigger);
        SubscribeLocalEvent<MountedFlashComponent, TriggerEvent>(OnTrigger);
    }

    private void OnAttemptTrigger(Entity<MountedFlashComponent> ent, ref AttemptTriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        if (ent.Comp.RequiresPower && !_power.IsPowered(ent.Owner))
            args.Cancelled = true;
    }

    private void OnTrigger(Entity<MountedFlashComponent> ent, ref TriggerEvent args)
    {
        if (args.Key != null && !ent.Comp.KeysIn.Contains(args.Key))
            return;

        _appearance.SetData(ent.Owner, FlashVisuals.Flashing, true);
        _light.SetEnabled(ent.Owner, true);

        var active = EnsureComp<ActiveMountedFlashComponent>(ent.Owner);
        active.ActiveUntil = _timing.CurTime + ent.Comp.FlashingTime;
        Dirty(ent.Owner, active);

        args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<ActiveMountedFlashComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (active.ActiveUntil >= curTime)
                continue;

            _appearance.SetData(uid, FlashVisuals.Flashing, false);
            _light.SetEnabled(uid, false);
            RemCompDeferred<ActiveMountedFlashComponent>(uid);
        }
    }
}
