// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.ManifestListings;
using Content.Server.Antag;
using Content.Server.GameTicking.Rules;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Server.Roles.Jobs;
using Content.Server.Store.Systems;
using Content.Server.Traitor.Uplink;
using Content.Shared._Mini.Spy;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Content.Shared.Random;
using Content.Shared.Random.Helpers;
using Content.Shared.Roles;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Content.Shared.Store.Components;
using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Mini.Spy;

public sealed partial class SpyRuleSystem : GameRuleSystem<SpyRuleComponent>
{
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private UplinkSystem _uplink = default!;
    [Dependency] private SpyUplinkSystem _spyUplink = default!;
    [Dependency] private SharedRoleSystem _role = default!;
    [Dependency] private SharedStationSystem _station = default!;
    [Dependency] private StoreSystem _store = default!;
    [Dependency] private PvsOverrideSystem _pvs = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MindComponent, PrependObjectivesSummaryTextEvent>(OnPrepend);

        _player.PlayerStatusChanged += StatusChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _player.PlayerStatusChanged -= StatusChanged;
    }

    private void StatusChanged(object? sender, SessionStatusEventArgs e)
    {
        if (e.NewStatus != SessionStatus.InGame)
            return;

        if (!_mind.TryGetMind(e.Session.UserId, out var mind))
            return;

        if (_spyUplink.TryGetSpyRoleMind(mind.Value) is not { } role ||
            _spyUplink.TryGetSpyRule(role.Comp2) is not { } rule)
            return;

        _pvs.AddSessionOverride(rule, e.Session);
    }

    protected override void ActiveTick(EntityUid uid,
        SpyRuleComponent component,
        GameRuleComponent gameRule,
        float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        var now = _timing.CurTime;

        if (component.LootPool.Count == 0)
            GenerateLootPool((uid, component));

        if (component.CurrentBounties.Count == 0)
        {
            RefreshBounties(uid, component, now);
            return;
        }

        if (component.NextRefresh > now)
            return;

        RefreshBounties(uid, component, now);
    }

    protected override void Started(EntityUid uid,
        SpyRuleComponent component,
        GameRuleComponent gameRule,
        GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        foreach (var station in _station.GetStations())
        {
            if (!TryComp<StationDataComponent>(station, out var data))
                continue;

            foreach (var grid in data.Grids)
            {
                component.StationMaps.Add(Transform(grid).MapID);
            }
        }
    }

    private void GenerateLootPool(Entity<SpyRuleComponent, StoreComponent?> ent)
    {
        var (uid, comp, store) = ent;

        if (!Resolve(uid, ref store))
            return;

        store.LastAvailableListings = _store.GetAvailableListings(uid, uid, store).ToHashSet();

        var tc = UplinkSystem.TelecrystalCurrencyPrototype;

        foreach (var listing in store.LastAvailableListings)
        {
            if (comp.BlockedListings.Contains(listing.ID) ||
                !listing.OriginalCost.TryGetValue(tc, out var cost) ||
                listing.ProductEntity == null)
                continue;

            if (!comp.DifficultyOverrides.TryGetValue(listing.ID, out var difficulty))
            {
                if (cost < 1 || cost > comp.MaxCost)
                    continue;

                difficulty = SpyBountyDifficulty.Easy;

                foreach (var (key, value) in comp.CostToDifficulty)
                {
                    if (cost < key)
                        break;

                    difficulty = value;
                }
            }

            comp.LootPool.GetOrNew(difficulty)[listing.ID] = 1f;
        }

        foreach (var proto in ProtoMan.EnumeratePrototypes<SpyRewardPrototype>())
        {
            comp.LootPool.GetOrNew(proto.Difficulty)[proto.ID] = proto.Weight;
        }
    }

    private void RefreshBounties(EntityUid uid, SpyRuleComponent rule, TimeSpan curTime)
    {
        foreach (var bounty in rule.CurrentBounties)
        {
            if (bounty.Claimed)
                rule.ClaimedBounties.Add(bounty.BountyProto);
        }

        foreach (var (difficulty, dict) in rule.CachedRewards)
        {
            var target = rule.LootPool.GetOrNew(difficulty);
            foreach (var (key, value) in dict)
            {
                target[key] = value;
            }
        }

        rule.CachedRewards.Clear();
        rule.CurrentBounties.Clear();
        rule.NextRefresh = curTime + rule.RefreshTime;

        if (rule.BountyPool is not { } pool || pool.Count < rule.NumBounties)
            GenerateBountyPool(rule);

        for (var i = 0; i < rule.NumBounties; i++)
        {
            if (!GetRandomBounty(uid, rule))
                break;
        }

        Dirty(uid, rule);
    }

    private void GenerateBountyPool(SpyRuleComponent rule)
    {
        rule.BountyPool = [];
        FillBountyPool(rule, rule.BountyPoolProto);

        // If we ran out of bounties reset claimed bounties and include them in selection
        if (rule.BountyPool.Count < rule.NumBounties)
        {
            rule.ClaimedBounties.Clear();
            rule.BountyPool.Clear();
            FillBountyPool(rule, rule.BountyPoolProto);
        }
    }

    private void FillBountyPool(SpyRuleComponent rule, ProtoId<WeightedRandomPrototype> random, bool recursion = true)
    {
        var index = ProtoMan.Index(random);
        foreach (var (key, value) in index.Weights)
        {
            if (ProtoMan.HasIndex<SpyBountyPrototype>(key))
            {
                if (!rule.UnavailableBounties.Contains(key) && !rule.ClaimedBounties.Contains(key))
                    rule.BountyPool!.Add(key, value);
                continue;
            }

            if (!recursion)
            {
                Log.Error($"Expected {key} to be SpyBountyPrototype");
                continue;
            }

            if (!ProtoMan.HasIndex<WeightedRandomPrototype>(key))
            {
                Log.Error($"Expected {key} to be SpyBountyPrototype or WeightedRandomPrototype");
                continue;
            }

            FillBountyPool(rule, key, false);
        }
    }

    [SubscribeLocalEvent]
    private void OnGetBriefing(Entity<SpyRoleComponent> ent, ref GetBriefingEvent args)
    {
        args.Append(ent.Comp.Briefing);
    }

    [SubscribeLocalEvent]
    private void AfterEntitySelected(Entity<SpyRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        MakeSpy(args.EntityUid, ent);
    }

    public bool MakeSpy(EntityUid spy, Entity<SpyRuleComponent> rule)
    {
        if (!_mind.TryGetMind(spy, out var mindId, out var mind))
        {
            Log.Debug($"MakeSpy {ToPrettyString(spy)} - failed, no Mind found");
            return false;
        }

        if (_player.TryGetSessionById(mind.UserId, out var session))
            _pvs.AddSessionOverride(rule, session);

        var briefing = Loc.GetString("spy-role-briefing-short");

        if (rule.Comp.GiveUplink)
            briefing = RequestUplink(spy, mindId, briefing);

        if (_role.MindHasRole<SpyRoleComponent>(mindId, out var role))
        {
            role.Value.Comp2.Briefing = briefing;
            role.Value.Comp2.Rule = rule.Owner;
            Dirty(role.Value);
        }

        if (rule.Comp.GiveBriefing)
            _antag.SendBriefing(spy, Loc.GetString("spy-role-greeting"), null, rule.Comp.GreetSoundNotification);

        return true;
    }

    private string RequestUplink(EntityUid spy, EntityUid mind, string briefing)
    {
        if (_uplink.FindUplinkTarget(spy) is not { } pda)
            return briefing + "\n" + Loc.GetString("spy-role-no-uplink-short");

        var uplink = EnsureComp<SpyUplinkComponent>(pda);
        uplink.OwnerMind = mind;
        Dirty(pda, uplink);

        if (_spyUplink.TryGetSpyRoleMind(mind) is { } role)
        {
            role.Comp2.OwnedUplink = pda;
            Dirty(role);
        }

        return briefing + "\n" + Loc.GetString("spy-role-uplink-pda-short");
    }

    public bool GetRandomBounty(EntityUid uid, SpyRuleComponent comp)
    {
        if (comp.BountyPool?.Count is null or 0)
            return false;

        // Skip bounties whose difficulty has no rewards left instead of aborting the whole batch.
        // E.g. the Hard pool is intentionally empty, so Hard bounties must not block other bounties.
        while (comp.BountyPool.Count > 0)
        {
            var selected = _random.Pick(comp.BountyPool);
            var index = ProtoMan.Index(selected);

            if (!comp.LootPool.TryGetValue(index.Difficulty, out var rewards) || rewards.Count == 0)
            {
                comp.BountyPool.Remove(selected);
                continue;
            }

            if (!index.Repeatable)
                comp.BountyPool.Remove(selected);

            var reward = _random.Pick(rewards);
            var weight = rewards[reward];
            rewards.Remove(reward);
            comp.CachedRewards.GetOrNew(index.Difficulty).Add(reward, weight);

            var ev = index.Selector.GetEvent();
            RaiseLocalEvent(uid, ev.Initialize(selected, reward));
            return true;
        }

        return false;
    }

    private void OnPrepend(Entity<MindComponent> ent, ref PrependObjectivesSummaryTextEvent args)
    {
        if (_spyUplink.TryGetSpyRoleMind(ent) is not { } role)
            return;

        args.Text += Loc.GetString("spy-role-claimed-bounties",
            ("name", Name(ent)),
            ("amount", role.Comp2.ClaimedBounties));
    }

    [SubscribeLocalEvent]
    private void OnStealTarget(Entity<SpyRuleComponent> ent, ref SpyStealTargetBountySelectorEvent args)
    {
        List<NetEntity> validEntities = [];
        var query = EntityQueryEnumerator<StealTargetComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!ent.Comp.StationMaps.Contains(xform.MapID) || comp.StealGroup != args.StealTarget)
                continue;

            validEntities.Add(GetNetEntity(uid));
        }

        if (validEntities.Count == 0)
        {
            Log.Warning($"No valid entities were found for spy bounty {args.Id}");
            ent.Comp.UnavailableBounties.Add(args.Id);
            return;
        }

        var target = ProtoMan.Index(args.StealTarget);

        var name = Loc.GetString("spy-bounty-default-name", ("item", Loc.GetString(target.Name)));
        var desc = Loc.GetString("spy-bounty-specific-desc", ("item", Loc.GetString(target.Name)));

        ent.Comp.CurrentBounties.Add(new SpyBounty
        {
            ValidEntities = validEntities,
            BountyProto = args.Id,
            Sprite = target.Sprite,
            Name = name,
            Description = desc,
            Reward = args.Reward,
        });
    }

    [SubscribeLocalEvent]
    private void OnPrototype(Entity<SpyRuleComponent> ent, ref SpyPrototypeBountySelectorEvent args)
    {
        var proto = ProtoMan.Index(args.Protos[0]);

        var name = Loc.GetString("spy-bounty-default-name", ("item", proto.Name));
        var desc = Loc.GetString("spy-bounty-default-desc", ("item", proto.Name));

        ent.Comp.CurrentBounties.Add(new SpyBounty
        {
            Protos = args.Protos,
            BountyProto = args.Id,
            Name = name,
            Description = desc,
            Reward = args.Reward,
        });
    }

    [SubscribeLocalEvent]
    private void OnSpecific(Entity<SpyRuleComponent> ent, ref SpySpecificEntityBountySelectorEvent args)
    {
        var proto = ProtoMan.Index(args.Protos[0]);
        var type = Factory.GetRegistration(args.QueryComp).Type;

        List<NetEntity> validEntities = [];

        var query = EntityManager.AllEntityQueryEnumerator(type);
        while (query.MoveNext(out var uid, out _))
        {
            if (!ent.Comp.StationMaps.Contains(Transform(uid).MapID) ||
                Prototype(uid) is not { } p ||
                !args.Protos.Contains(p))
                continue;

            validEntities.Add(GetNetEntity(uid));
        }

        if (validEntities.Count == 0)
        {
            Log.Warning($"No valid entities were found for spy bounty {args.Id}");
            ent.Comp.UnavailableBounties.Add(args.Id);
            return;
        }

        var name = Loc.GetString("spy-bounty-default-name", ("item", proto.Name));
        var desc = Loc.GetString("spy-bounty-specific-desc", ("item", proto.Name));

        ent.Comp.CurrentBounties.Add(new SpyBounty
        {
            ValidEntities = validEntities,
            Protos = args.Protos,
            BountyProto = args.Id,
            Name = name,
            Description = desc,
            Reward = args.Reward,
        });
    }
}
