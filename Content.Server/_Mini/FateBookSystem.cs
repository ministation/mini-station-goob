// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared._Mini;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Gravity;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Speech;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Maths;

namespace Content.Server._Mini;

[RegisterComponent]
public sealed partial class FateBookComponent : Component
{
    public readonly List<EntityUid> Targets = new();
}

[RegisterComponent]
public sealed partial class FateLinkComponent : Component
{
    public EntityUid Book;
    public bool Floating;
    public bool Suffocating;
    public bool Blinded;
}

[RegisterComponent]
public sealed partial class FateBarkComponent : Component;

public sealed class FateBookSystem : EntitySystem
{
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly BlindableSystem _vision = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly StatusEffectsSystem _status = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedGravitySystem _gravity = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FateBarkComponent, StatusEffectRelayedEvent<AccentGetEvent>>(OnBark);
        SubscribeLocalEvent<FateBookComponent, AfterInteractEvent>(Bind);
        SubscribeLocalEvent<FateBookComponent, BoundUIOpenedEvent>((uid, book, args) => Refresh((uid, book)));
        SubscribeLocalEvent<FateBookComponent, FateBookMessage>(Cast);
        SubscribeLocalEvent<FateBookComponent, ComponentShutdown>(ShutdownBook);
        SubscribeLocalEvent<FateLinkComponent, CanSeeAttemptEvent>(OnSeeAttempt);
        SubscribeLocalEvent<FateLinkComponent, IsWeightlessEvent>(OnGravity);
        SubscribeLocalEvent<FateLinkComponent, InhaledGasEvent>(OnInhale, before: new[] { typeof(RespiratorSystem) });
    }

    private void OnBark(Entity<FateBarkComponent> ent, ref StatusEffectRelayedEvent<AccentGetEvent> args)
    {
        args.Args.Message = Loc.GetString("fate-woof");
    }

    private void OnSeeAttempt(EntityUid uid, FateLinkComponent link, CanSeeAttemptEvent args)
    {
        if (link.Blinded)
            args.Cancel();
    }

    private void OnInhale(Entity<FateLinkComponent> ent, ref InhaledGasEvent args)
    {
        if (ent.Comp.Suffocating)
            args.Handled = true;
    }

    private void OnGravity(Entity<FateLinkComponent> ent, ref IsWeightlessEvent args)
    {
        if (ent.Comp.Floating)
            args = new IsWeightlessEvent(true, true);
    }

    private void Bind(EntityUid uid, FateBookComponent book, AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not {} target ||
            !HasComp<MobStateComponent>(target) || !_hands.IsHolding(args.User, uid) ||
            HasComp<FateLinkComponent>(target))
            return;

        args.Handled = true;
        AddComp<FateLinkComponent>(target).Book = uid;
        book.Targets.Add(target);
        SpawnAtPosition("EffectSparks", Transform(target).Coordinates);
        Refresh((uid, book));
    }

    private void Cast(EntityUid uid, FateBookComponent book, FateBookMessage args)
    {
        if (!_hands.IsHolding(args.Actor, uid))
            return;

        var target = GetEntity(args.Target);
        if (!TryComp<FateLinkComponent>(target, out var link) || link.Book != uid)
        {
            Refresh((uid, book));
            return;
        }

        switch (args.Spell)
        {
            case FateSpell.Float:
                link.Floating = !link.Floating;
                _gravity.RefreshWeightless(target);
                break;
            case FateSpell.Breath:
                link.Suffocating = !link.Suffocating && HasComp<RespiratorComponent>(target);
                break;
            case FateSpell.Blind:
                link.Blinded = !link.Blinded && HasComp<BlindableComponent>(target);
                _vision.UpdateIsBlind(target);
                break;
            case FateSpell.Throw:
                if (args.ThrowDirection is < Direction.South or > Direction.SouthWest)
                    return;

                var impulse = args.ThrowDirection.ToVec() * 5f;
                if (Transform(target).GridUid is { } grid)
                    impulse = _transform.GetWorldRotation(grid).RotateVec(impulse);

                _throwing.TryThrow(target, impulse, baseThrowSpeed: 10f, user: args.Actor,
                    pushbackRatio: 0f, recoil: false);
                return;
            case FateSpell.Heal:
                if (!_mobState.IsDead(target))
                    _damage.ClearAllDamage(target);
                break;
            case FateSpell.Stun:
                _stun.TryUpdateStunDuration(target, TimeSpan.FromSeconds(3));
                break;
            case FateSpell.Sparks:
                SpawnAtPosition("EffectSparks", Transform(target).Coordinates);
                break;
            case FateSpell.Recall:
                _transform.SetMapCoordinates(target, _transform.GetMapCoordinates(args.Actor));
                SpawnAtPosition("EffectTeleportation", Transform(target).Coordinates);
                break;
            case FateSpell.Swap:
                var origin = _transform.GetMapCoordinates(args.Actor);
                var destination = _transform.GetMapCoordinates(target);
                if (origin.MapId != destination.MapId || args.Actor == target)
                    return;

                _transform.SetMapCoordinates(target, origin);
                _transform.SetMapCoordinates(args.Actor, destination);
                SpawnAtPosition("EffectTeleportation", Transform(target).Coordinates);
                SpawnAtPosition("EffectTeleportation", Transform(args.Actor).Coordinates);
                break;
            case FateSpell.Flip:
            case FateSpell.Laugh:
                _chat.TryEmoteWithChat(target, args.Spell == FateSpell.Flip ? "Flip" : "Laugh",
                    ignoreActionBlocker: true, forceEmote: true);
                break;
            case FateSpell.Rainbow:
                _status.TryUpdateStatusEffectDuration(target, "MiniFateRainbow", TimeSpan.FromSeconds(10));
                break;
            case FateSpell.Bark:
                _status.TryRemoveStatusEffect(target, "MiniFateScramble");
                _audio.PlayPvs(new SoundPathSpecifier("/Audio/Animals/dog_bark1.ogg"), target);
                _status.TryUpdateStatusEffectDuration(target, "MiniFateBark", TimeSpan.FromSeconds(20));
                break;
            case FateSpell.Scramble:
                _status.TryRemoveStatusEffect(target, "MiniFateBark");
                _status.TryUpdateStatusEffectDuration(target, "MiniFateScramble", TimeSpan.FromSeconds(20));
                break;
            case FateSpell.Release:
                Release(target);
                break;
        }
        Refresh((uid, book));
    }

    private void Refresh(Entity<FateBookComponent> ent)
    {
        var book = ent.Comp;
        var entries = new List<FateEntry>();
        book.Targets.RemoveAll(uid => !HasComp<FateLinkComponent>(uid));
        foreach (var uid in book.Targets)
        {
            var link = Comp<FateLinkComponent>(uid);
            entries.Add(new FateEntry(GetNetEntity(uid), Name(uid), link.Floating,
                link.Suffocating, HasComp<RespiratorComponent>(uid), link.Blinded, HasComp<BlindableComponent>(uid)));
        }
        _ui.SetUiState(ent.Owner, FateBookKey.Main, new FateBookState(entries.ToArray()));
    }

    private void ShutdownBook(EntityUid bookUid, FateBookComponent book, ComponentShutdown args)
    {
        foreach (var uid in book.Targets)
        {
            if (!TerminatingOrDeleted(uid) && TryComp<FateLinkComponent>(uid, out var link) && link.Book == bookUid)
                Release(uid);
        }
    }

    private void Release(EntityUid target)
    {
        _status.TryRemoveStatusEffect(target, "MiniFateRainbow");
        _status.TryRemoveStatusEffect(target, "MiniFateBark");
        _status.TryRemoveStatusEffect(target, "MiniFateScramble");
        RemComp<FateLinkComponent>(target);
        _vision.UpdateIsBlind(target);
        _gravity.RefreshWeightless(target);
    }
}
