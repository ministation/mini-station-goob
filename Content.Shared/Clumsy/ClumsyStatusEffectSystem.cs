// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.CCVar;
using Content.Shared.Chemistry.Events;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Events;
using Content.Shared.Clumsy.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.IdentityManagement;
using Content.Shared.Medical;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared.Clumsy;

/// <summary>
/// Handles status effects which cause the afflicted to randomly fail certain events.
/// </summary>
public sealed partial class ClumsyStatusEffectSystem : EntitySystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    /// <summary>
    /// The entity the status effect is applied to, or null if the effect is not applied to anything.
    /// </summary>
    private EntityUid? GetTarget(EntityUid status)
    {
        if (!TryComp<StatusEffectComponent>(status, out var statusComp))
            return null;

        return statusComp.AppliedTo;
    }

    [SubscribeLocalEvent]
    private void OnCatchAttempt(Entity<ClumsyCatchStatusEffectComponent> status, ref StatusEffectRelayedEvent<CatchAttemptEvent> args)
    {
        if (args.Args.Cancelled || GetTarget(status.Owner) is not { } target)
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, status.Comp.ClumsyChance, GetNetEntity(status), GetNetEntity(target)))
            return;

        var catchArgs = args.Args;
        catchArgs.Cancelled = true;
        args.Args = catchArgs;

        if (status.Comp.FailDamage != null)
            _damageable.ChangeDamage(target, status.Comp.FailDamage, origin: args.Args.Item);

        if (_net.IsClient)
            return;

        if (status.Comp.SelfFailedMessage != null)
            _popup.PopupEntity(Loc.GetString(status.Comp.SelfFailedMessage, ("item", args.Args.Item)), target, target);

        if (status.Comp.OtherFailedMessage != null)
            _popup.PopupEntity(Loc.GetString(status.Comp.OtherFailedMessage, ("item", args.Args.Item), ("catcher", Identity.Entity(target, EntityManager))), target);

        _audio.PlayPvs(status.Comp.ClumsySound, target);
    }

    [SubscribeLocalEvent]
    private void OnBeforeDefibrillatorZapsEvent(Entity<ClumsyDefibStatusEffectComponent> status, ref StatusEffectRelayedEvent<SelfBeforeDefibrillatorZapsEvent> args)
    {
        if (GetTarget(status.Owner) is not { } target)
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, status.Comp.ClumsyChance, GetNetEntity(status), GetNetEntity(target)))
            return;

        var defibArgs = args.Args;
        defibArgs.DefibTarget = defibArgs.EntityUsingDefib;
        args.Args = defibArgs;

        if (status.Comp.FailedMessage != null)
            _popup.PopupEntity(Loc.GetString(status.Comp.FailedMessage), target, target);

        _audio.PlayPredicted(status.Comp.ClumsySound, target, target);
    }

    [SubscribeLocalEvent]
    private void OnBeforeGunShotEvent(Entity<ClumsyGunStatusEffectComponent> status, ref StatusEffectRelayedEvent<SelfBeforeGunShotEvent> args)
    {
        if (args.Args.Cancelled || args.Args.Gun.Comp.ClumsyProof)
            return;

        if (GetTarget(status.Owner) is not { } target)
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, status.Comp.ClumsyChance, GetNetEntity(status), GetNetEntity(target)))
            return;

        args.Args.Cancel();

        if (status.Comp.FailDamage != null)
            _damageable.ChangeDamage(target, status.Comp.FailDamage, origin: args.Args.Gun);

        _stun.TryUpdateParalyzeDuration(target, status.Comp.StunDuration);

        if (status.Comp.FailedMessage != null)
            _popup.PopupClient(Loc.GetString(status.Comp.FailedMessage, ("gun", args.Args.Gun)), target, target);

        _audio.PlayPredicted(status.Comp.GunShootFailSound, args.Args.Gun, target);
        _audio.PlayPredicted(status.Comp.ClumsySound, args.Args.Gun, target);
    }

    [SubscribeLocalEvent]
    private void OnBeforeInjectEvent(Entity<ClumsyInjectorStatusEffectComponent> status, ref StatusEffectRelayedEvent<SelfBeforeInjectEvent> args)
    {
        if (GetTarget(status.Owner) is not { } target)
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, status.Comp.ClumsyChance, GetNetEntity(status), GetNetEntity(target)))
            return;

        var injectArgs = args.Args;
        injectArgs.TargetGettingInjected = injectArgs.EntityUsingInjector;

        if (status.Comp.FailedMessage != null)
            injectArgs.OverrideMessage = Loc.GetString(status.Comp.FailedMessage);

        args.Args = injectArgs;

        _audio.PlayPredicted(status.Comp.ClumsySound, target, target);
    }

    [SubscribeLocalEvent]
    private void OnBeforeClimbEvent(Entity<ClumsyVaultStatusEffectComponent> status, ref StatusEffectRelayedEvent<SelfBeforeClimbEvent> args)
    {
        if (args.Args.Cancelled || GetTarget(status.Owner) is not { } target)
            return;

        if (!_cfg.GetCVar(CCVars.GameTableBonk))
            return;

        if (!SharedRandomExtensions.PredictedProb(_timing, status.Comp.ClumsyChance, GetNetEntity(status), GetNetEntity(target)))
            return;

        var climbArgs = args.Args;
        climbArgs.Cancel();

        var stunTime = TimeSpan.FromSeconds(2.5);
        if (TryComp<BonkableComponent>(args.Args.BeingClimbedOn.Owner, out var bonkComp))
        {
            stunTime = bonkComp.BonkTime;

            if (bonkComp.BonkDamage != null)
                _damageable.ChangeDamage(target, bonkComp.BonkDamage, true);
        }

        _stun.TryUpdateParalyzeDuration(target, stunTime);

        args.Args = climbArgs;

        var puttingOnTable = Identity.Entity(args.Args.PuttingOnTable, EntityManager);
        var gettingPutOnTable = Identity.Entity(args.Args.GettingPutOnTable, EntityManager);

        if (args.Args.PuttingOnTable == args.Args.GettingPutOnTable)
        {
            if (status.Comp.SelfFailedMessage != null)
                _popup.PopupPredicted(
                    Loc.GetString(status.Comp.SelfFailedMessage, ("bonkable", args.Args.BeingClimbedOn)),
                    Loc.GetString(status.Comp.OtherFailedMessage ?? status.Comp.SelfFailedMessage, ("victim", gettingPutOnTable), ("bonkable", args.Args.BeingClimbedOn)),
                    target,
                    target);
        }
        else
        {
            if (status.Comp.ForcedMessage != null)
                _popup.PopupPredicted(
                    Loc.GetString(status.Comp.ForcedMessage, ("bonker", puttingOnTable), ("victim", gettingPutOnTable), ("bonkable", args.Args.BeingClimbedOn)),
                    target,
                    null);
        }

        _audio.PlayPredicted(status.Comp.ClumsySound, target, target);
    }
}
