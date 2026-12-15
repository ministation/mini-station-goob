// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.ManifestListings;
using Content.Shared._Goobstation.Wizard.FadingTimedDespawn;
using Content.Shared._Mini.Spy;
using Content.Shared._Mini.Spy.Ui;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Store;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Mini.Spy;

/// <summary>
/// Server-side interaction logic for the spy uplink: stealing targets and collecting rewards.
/// </summary>
public sealed class SpyUplinkServerSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _admin = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _role = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SpyUplinkSystem _spyUplink = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpyUplinkComponent, SpyStealDoAfterEvent>(OnSteal);
        SubscribeLocalEvent<SpyUplinkComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<SpyUplinkComponent, GetVerbsEvent<UtilityVerb>>(OnGetVerbs);
        SubscribeLocalEvent<SpyUplinkComponent, GetVerbsEvent<Verb>>(OnGetVerb);
        SubscribeLocalEvent<PdaComponent, GetVerbsEvent<Verb>>(OnGetPdaVerb);
        SubscribeLocalEvent<PdaComponent, SpyMakeUplinkDoAfterEvent>(OnNewUplinkDoafter);
        SubscribeLocalEvent<SpyUplinkComponent, SpyRewardSelectedMessage>(OnCollectReward);
        SubscribeLocalEvent<SpyUplinkComponent, ExaminedEvent>(OnExamine);
    }

    private void OnSteal(Entity<SpyUplinkComponent> ent, ref SpyStealDoAfterEvent args)
    {
        RemCompDeferred<ActiveScannerComponent>(ent);

        var protoId = args.Bounty;

        if (args.Cancelled || args.Handled || args.Target is not { } target || !TryGetEntity(args.Rule, out var rule) ||
            !TryComp(rule, out SpyRuleComponent? ruleComp) ||
            ruleComp.CurrentBounties.FirstOrDefault(x => x.BountyProto == protoId) is not { } bounty ||
            !TryGetEntity(args.StealTarget, out var stealTarget) ||
            !IsStealable(target, bounty, args.User, out var st) || st != stealTarget.Value ||
            _spyUplink.TryGetSpyRole(args.User) is not { } role)
            return;

        _admin.Add(LogType.EntityDelete, LogImpact.Low, $"{args.User:user} used spy uplink to steal {st}");

        // Fade the stolen item out, then delete it.
        var fade = EnsureComp<FadingTimedDespawnComponent>(st);
        fade.Lifetime = 0f;
        fade.FadeOutTime = 2f;
        Dirty(st, fade);

        args.Handled = true;

        bounty.Claimed = true;
        Dirty(rule.Value, ruleComp);
        role.Comp2.ClaimedBounties++;
        _audio.PlayPredicted(ent.Comp.StealEndSound, ent, args.User);

        var reward = bounty.Reward;
        role.Comp2.AvailableRewards.Add(reward);
        Dirty(role);

        _spyUplink.RefreshUi(ent.Owner);

        if (_net.IsClient)
            return;

        var difficulty = ProtoMan.Index(protoId).Difficulty;
        var chanceToRemoveFromPool = ruleComp.ChancesToRemoveRewardFromPool[difficulty];
        if (ProtoMan.TryIndex<SpyRewardPrototype>(reward, out var index) &&
            index.RemoveFromPoolChanceOverride is { } chance)
            chanceToRemoveFromPool = chance;

        if (_random.Prob(Math.Clamp(chanceToRemoveFromPool, 0f, 1f)))
            ruleComp.CachedRewards[difficulty].Remove(reward);
    }

    private void OnInteract(Entity<SpyUplinkComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.CanReach || args.Target is not { } target)
            return;

        var user = args.User;

        if (_spyUplink.TryGetSpyRule(user) is not { } rule)
            return;

        args.Handled = true;
        TrySteal(target, ent, user, rule);
    }

    private void OnGetVerbs(Entity<SpyUplinkComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanComplexInteract || !args.CanInteract || !args.CanAccess)
            return;

        var target = args.Target;
        var user = args.User;

        if (_spyUplink.TryGetSpyRule(user) is not { } rule)
            return;

        args.Verbs.Add(new UtilityVerb
        {
            Priority = 20,
            Act = () => TrySteal(target, ent, user, rule),
            Text = Loc.GetString("spy-uplink-steal-verb"),
        });
    }

    private void OnGetVerb(Entity<SpyUplinkComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanComplexInteract || !args.CanInteract || !args.CanAccess)
            return;

        var user = args.User;

        if (_spyUplink.TryGetSpyRule(user) is not { } rule)
            return;

        args.Verbs.Add(new Verb
        {
            Priority = 20,
            Act = () => OpenUi(user, ent, rule),
            Text = Loc.GetString("spy-uplink-open-verb"),
        });
    }

    private void OnGetPdaVerb(Entity<PdaComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanComplexInteract || !args.CanInteract || !args.CanAccess || HasComp<SpyUplinkComponent>(ent))
            return;

        var user = args.User;

        if (_spyUplink.TryGetSpyRole(user) is not { } role)
            return;

        args.Verbs.Add(new Verb
        {
            Priority = 20,
            Act = () => MakeUplink(ent, user, role),
            Text = Loc.GetString("spy-uplink-new"),
        });
    }

    private void MakeUplink(EntityUid uplink, EntityUid user, Entity<MindRoleComponent, SpyRoleComponent> role)
    {
        if (role.Comp2.OwnedUplink is { } oldUplink && uplink == oldUplink)
            return;

        var doArgs = new DoAfterArgs(EntityManager,
            user,
            role.Comp2.MakeUplinkTime,
            new SpyMakeUplinkDoAfterEvent(),
            uplink,
            used: uplink)
        {
            MultiplyDelay = false,
            BreakOnDropItem = true,
            NeedHand = true,
            BreakOnHandChange = true,
            BreakOnMove = true,
        };

        _doAfter.TryStartDoAfter(doArgs);
    }

    private void OnNewUplinkDoafter(Entity<PdaComponent> ent, ref SpyMakeUplinkDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;

        if (HasComp<SpyUplinkComponent>(ent) || !_mind.TryGetMind(args.User, out var mind, out _) ||
            _spyUplink.TryGetSpyRoleMind(mind) is not { } role)
            return;

        if (role.Comp2.OwnedUplink is { } oldUplink)
        {
            if (ent.Owner == oldUplink)
                return;

            if (Exists(oldUplink))
                RemCompDeferred<SpyUplinkComponent>(oldUplink);
        }

        var uplink = EnsureComp<SpyUplinkComponent>(ent);
        uplink.OwnerMind = mind;
        Dirty(ent, uplink);

        role.Comp2.OwnedUplink = ent;
        Dirty(role);
    }

    private void OnCollectReward(Entity<SpyUplinkComponent> ent, ref SpyRewardSelectedMessage args)
    {
        if (!_mind.TryGetMind(args.Actor, out var mind, out _) ||
            _spyUplink.TryGetSpyRoleMind(mind) is not { } role ||
            _spyUplink.TryGetSpyRule(role.Comp2) is not { } rule ||
            !role.Comp2.AvailableRewards.Contains(args.Id))
            return;

        ListingPrototype? listingProto = null;
        if (ProtoMan.HasIndex<SpyRewardPrototype>(args.Id))
        {
            if (!ProtoMan.Index<SpyRewardPrototype>(args.Id).RewardSelection.Contains(args.Listing))
                return;

            listingProto = ProtoMan.Index(args.Listing);
        }
        else if (args.Id == args.Listing)
            listingProto = ProtoMan.Index(args.Listing);

        role.Comp2.AvailableRewards.Remove(args.Id);
        Dirty(role);

        if (listingProto is not { } proto)
            return;

        var product = PredictedSpawnAtPosition(proto.ProductEntity, Transform(args.Actor).Coordinates);
        _hands.PickupOrDrop(args.Actor, product);

        if (_net.IsClient)
            return;

        // Raise purchase event so that listing appears in roundend screen
        var listing = new ListingDataWithCostModifiers(proto);
        listing.AddCostModifier("spyuplink", listing.Cost.ToDictionary(x => x.Key, x => -x.Value));
        listing.PurchaseAmount =
            CompOrNull<MindListingsComponent>(mind)?.Listings.GetValueOrDefault(rule.Id)?.FirstOrDefault(x => x.ID == listing.ID)?.PurchaseAmount ?? 0;
        listing.PurchaseAmount++;
        var ev = new ListingPurchasedEvent(args.Actor, rule, listing);
        RaiseLocalEvent(mind, ref ev);
    }

    private void OnExamine(Entity<SpyUplinkComponent> ent, ref ExaminedEvent args)
    {
        if (!_mind.TryGetMind(args.Examiner, out var mind, out _) || ent.Comp.OwnerMind != mind)
            return;

        args.PushMarkup(Loc.GetString("spy-uplink-examine-message"));
    }

    private void TrySteal(EntityUid uid,
        Entity<SpyUplinkComponent> uplink,
        EntityUid user,
        EntityUid ruleUid)
    {
        if (!TryComp<SpyRuleComponent>(ruleUid, out var ruleComp))
            return;

        if (HasComp<ActiveScannerComponent>(uplink))
            return;

        foreach (var bounty in ruleComp.CurrentBounties)
        {
            if (!IsStealable(uid, bounty, user, out var target))
                continue;

            Steal(uid, uplink, user, bounty, ruleUid, target);
            return;
        }

        var item = Identity.Entity(uid, EntityManager);
        _popup.PopupEntity(Loc.GetString("spy-uplink-steal-fail", ("target", item)), user, user, PopupType.MediumCaution);
    }

    private void Steal(EntityUid uid,
        Entity<SpyUplinkComponent> uplink,
        EntityUid user,
        SpyBounty bounty,
        EntityUid rule,
        EntityUid stealTarget)
    {
        var proto = ProtoMan.Index(bounty.BountyProto);
        var doArgs = new DoAfterArgs(EntityManager,
            user,
            proto.TheftTime,
            new SpyStealDoAfterEvent(bounty.BountyProto, GetNetEntity(rule), GetNetEntity(stealTarget)),
            uplink,
            uid,
            uplink)
        {
            MultiplyDelay = false,
            BreakOnDropItem = true,
            NeedHand = true,
            BreakOnHandChange = true,
            BreakOnMove = true,
        };

        if (!_doAfter.TryStartDoAfter(doArgs))
            return;

        _audio.PlayPredicted(uplink.Comp.StealStartSound, uplink, user);

        var now = _timing.CurTime;

        var scanner = EnsureComp<ActiveScannerComponent>(uplink);
        scanner.ScannedObject = uid;
        scanner.ScanStartTime = now;
        scanner.ScanEndTime = now + proto.TheftTime;
        Dirty(uplink, scanner);
    }

    private void OpenUi(EntityUid user, EntityUid uplink, EntityUid ruleUid)
    {
        if (!TryComp<SpyRuleComponent>(ruleUid, out _))
            return;

        _ui.OpenUi(uplink, SpyUplinkUiKey.Key, user);
        _spyUplink.RefreshUi(uplink);
    }

    public bool IsStealable(EntityUid uid, SpyBounty bounty, EntityUid user, out EntityUid stealTarget)
    {
        stealTarget = uid;

        if (!_spyUplink.CanClaim(bounty, user))
            return false;

        if (HasComp<FadingTimedDespawnComponent>(uid))
            return false;

        if (bounty.ValidEntities.Count == 0)
            return bounty.Protos is { } protos && Prototype(uid)?.ID is { } id && protos.Contains(id);

        foreach (var netValid in bounty.ValidEntities)
        {
            var valid = GetEntity(netValid);
            if (valid == uid)
                return true;

            foreach (var container in _container.GetContainingContainers(valid))
            {
                if (container.Owner != uid)
                    continue;

                stealTarget = valid;
                return true;
            }
        }

        return false;
    }
}
