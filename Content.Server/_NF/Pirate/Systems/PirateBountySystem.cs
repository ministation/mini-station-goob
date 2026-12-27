// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Server._NF.Cargo.Components;
using Content.Server._NF.Contraband.Components;
using Content.Server._NF.Pirate.Components;
using Content.Server.NameIdentifier;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared._NF.Pirate;
using Content.Shared._NF.Pirate.Components;
using Content.Shared._NF.Pirate.Events;
using Content.Shared._NF.Pirate.Prototypes;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.NameIdentifier;
using Content.Shared.Paper;
using Content.Shared.Stacks;
using Content.Shared.Station;
using JetBrains.Annotations;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._NF.Pirate.Systems;

/// <summary>
/// Autonomous pirate bounty system. The bounty database lives on the outpost grid
/// (added by the outpost spawn group); consoles look it up on their own grid.
/// </summary>
public sealed partial class PirateBountySystem : EntitySystem
{
    [Dependency] private readonly AccessReaderSystem _accessReader = default!;
    [Dependency] private readonly ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly NameIdentifierSystem _nameIdentifier = default!;
    [Dependency] private readonly PaperSystem _paper = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly StackSystem _stack = default!;
    [Dependency] private readonly SharedStationSystem _station = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private const string PirateBountyNameIdentifierGroup = "Bounty";
    private readonly TimeSpan _redemptionDelay = TimeSpan.FromSeconds(2);

    private EntityQuery<TransformComponent> _xformQuery;

    public override void Initialize()
    {
        base.Initialize();

        _xformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<PirateBountyConsoleComponent, BoundUIOpenedEvent>(OnPirateBountyConsoleOpened);
        SubscribeLocalEvent<PirateBountyConsoleComponent, PirateBountyAcceptMessage>(OnPirateBountyAccept);
        SubscribeLocalEvent<PirateBountyConsoleComponent, PirateBountySkipMessage>(OnSkipPirateBountyMessage);
        SubscribeLocalEvent<PirateBountyRedemptionConsoleComponent, PirateBountyRedemptionMessage>(OnRedeemBounty);
        SubscribeLocalEvent<SectorPirateBountyDatabaseComponent, MapInitEvent>(OnPirateMapInit);
    }

    /// <summary>
    /// Finds the bounty database on the console's grid, falling back to the owning station.
    /// </summary>
    private bool TryGetBountyDatabase(EntityUid uid,
        out EntityUid serviceId,
        [NotNullWhen(true)] out SectorPirateBountyDatabaseComponent? db)
    {
        serviceId = EntityUid.Invalid;
        db = null;

        TransformComponent? xform = null;
        if (_xformQuery.TryGetComponent(uid, out xform) && xform.GridUid is { } gridUid &&
            TryComp(gridUid, out db))
        {
            serviceId = gridUid;
            return true;
        }

        if (_station.GetOwningStation(uid, xform) is { } stationUid && TryComp(stationUid, out db))
        {
            serviceId = stationUid;
            return true;
        }

        db = null;
        return false;
    }

    private void OnPirateBountyConsoleOpened(EntityUid uid, PirateBountyConsoleComponent component, BoundUIOpenedEvent args)
    {
        if (!TryGetBountyDatabase(uid, out _, out var db))
            return;

        if (!_ui.HasUi(uid, PirateConsoleUiKey.Bounty))
            return;

        var untilNextSkip = db.NextSkipTime - _timing.CurTime;
        _ui.SetUiState(uid, PirateConsoleUiKey.Bounty, new PirateBountyConsoleState(db.Bounties, untilNextSkip));
    }

    private void OnPirateBountyAccept(EntityUid uid, PirateBountyConsoleComponent component, PirateBountyAcceptMessage args)
    {
        if (!args.Actor.Valid)
            return;

        if (_timing.CurTime < component.NextPrintTime)
            return;

        if (!TryGetBountyDatabase(uid, out var serviceId, out var db))
            return;

        if (!TryGetPirateBountyFromId(serviceId, args.BountyId, out var bounty, db))
            return;

        var bountyObj = bounty.Value;

        // Check if the crate for this bounty has already been summoned.
        if (bountyObj.Accepted || !_proto.TryIndex(bountyObj.Bounty, out var bountyPrototype))
            return;

        var bountyData = new PirateBountyData(bountyPrototype, bountyObj.Id, true);
        TryOverwritePirateBountyFromId(serviceId, bountyData, db);

        if (bountyPrototype.SpawnChest)
        {
            var chest = Spawn(component.BountyCrateId, Transform(uid).Coordinates);
            SetupPirateBountyChest(chest, bountyData, bountyPrototype);
            _audio.PlayPvs(component.SpawnChestSound, uid);
        }
        else
        {
            var label = Spawn(component.BountyLabelId, Transform(uid).Coordinates);
            SetupPirateBountyManifest(label, bountyData, bountyPrototype);
            _audio.PlayPvs(component.PrintSound, uid);
        }

        component.NextPrintTime = _timing.CurTime + component.PrintDelay;
        UpdatePirateBountyConsoles();
    }

    private void OnSkipPirateBountyMessage(EntityUid uid, PirateBountyConsoleComponent component, PirateBountySkipMessage args)
    {
        if (!TryGetBountyDatabase(uid, out var serviceId, out var db))
            return;

        if (_timing.CurTime < db.NextSkipTime)
            return;

        if (!TryGetPirateBountyFromId(serviceId, args.BountyId, out var bounty, db))
            return;

        if (!args.Actor.Valid)
            return;

        var mob = args.Actor;
        if (TryComp<AccessReaderComponent>(uid, out var accessReaderComponent) &&
            !_accessReader.IsAllowed(mob, uid, accessReaderComponent))
        {
            _audio.PlayPvs(component.DenySound, uid);
            return;
        }

        if (!TryRemovePirateBounty(serviceId, bounty.Value.Id, db))
            return;

        FillPirateBountyDatabase(serviceId, db);
        if (bounty.Value.Accepted)
            db.NextSkipTime = _timing.CurTime + db.SkipDelay;
        else
            db.NextSkipTime = _timing.CurTime + db.CancelDelay;

        if (_ui.HasUi(uid, PirateConsoleUiKey.Bounty))
        {
            var untilNextSkip = db.NextSkipTime - _timing.CurTime;
            _ui.SetUiState(uid, PirateConsoleUiKey.Bounty, new PirateBountyConsoleState(db.Bounties, untilNextSkip));
        }

        _audio.PlayPvs(component.SkipSound, uid);
    }

    private void SetupPirateBountyChest(EntityUid uid, PirateBountyData bounty, PirateBountyPrototype prototype)
    {
        _meta.SetEntityName(uid, Loc.GetString("pirate-bounty-chest-name", ("id", bounty.Id)));

        var message = new FormattedMessage();
        message.AddMarkupOrThrow(Loc.GetString("pirate-bounty-chest-description-start"));
        foreach (var entry in prototype.Entries)
        {
            message.PushNewline();
            message.AddMarkupOrThrow(Loc.GetString("pirate-bounty-chest-manifest-entry",
                ("amount", entry.Amount),
                ("item", Loc.GetString(entry.Name))));
        }
        message.PushNewline();
        message.AddMarkupOrThrow(Loc.GetString("pirate-bounty-console-manifest-reward", ("reward", prototype.Reward)));

        _meta.SetEntityDescription(uid, message.ToMarkup());

        if (TryComp<PirateBountyLabelComponent>(uid, out var label))
            label.Id = bounty.Id;
    }

    private void SetupPirateBountyManifest(EntityUid uid, PirateBountyData bounty, PirateBountyPrototype prototype, PaperComponent? paper = null)
    {
        _meta.SetEntityName(uid, Loc.GetString("pirate-bounty-manifest-name", ("id", bounty.Id)));

        if (!Resolve(uid, ref paper))
            return;

        var msg = new FormattedMessage();
        msg.AddMarkupOrThrow(Loc.GetString("pirate-bounty-manifest-header", ("id", bounty.Id)));
        msg.PushNewline();
        msg.AddMarkupOrThrow(Loc.GetString("pirate-bounty-manifest-list-start"));
        msg.PushNewline();
        foreach (var entry in prototype.Entries)
        {
            msg.AddMarkupOrThrow(Loc.GetString("pirate-bounty-manifest-entry",
                ("amount", entry.Amount),
                ("item", Loc.GetString(entry.Name))));
            msg.PushNewline();
        }
        msg.AddMarkupOrThrow(Loc.GetString("pirate-bounty-console-manifest-reward", ("reward", prototype.Reward)));

        _paper.SetContent((uid, paper), msg.ToMarkup());
    }

    private void OnPirateMapInit(EntityUid uid, SectorPirateBountyDatabaseComponent component, MapInitEvent args)
    {
        FillPirateBountyDatabase(uid, component);
    }

    /// <summary>
    /// Fills up the bounty database with random bounties.
    /// </summary>
    public void FillPirateBountyDatabase(EntityUid serviceId, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!Resolve(serviceId, ref component))
            return;

        while (component.Bounties.Count < component.MaxBounties)
        {
            if (!TryAddPirateBounty(serviceId, component))
                break;
        }

        UpdatePirateBountyConsoles();
    }

    [PublicAPI]
    public bool TryAddPirateBounty(EntityUid serviceId, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!Resolve(serviceId, ref component))
            return false;

        var allBounties = _proto.EnumeratePrototypes<PirateBountyPrototype>().ToList();
        if (allBounties.Count == 0)
            return false;

        var filteredBounties = allBounties.Where(proto => component.Bounties.All(b => b.Bounty.Id != proto.ID)).ToList();
        var pool = filteredBounties.Count == 0 ? allBounties : filteredBounties;
        var bounty = _random.Pick(pool);
        return TryAddPirateBounty(serviceId, bounty, component);
    }

    [PublicAPI]
    public bool TryAddPirateBounty(EntityUid serviceId, string bountyId, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!_proto.TryIndex<PirateBountyPrototype>(bountyId, out var bounty))
            return false;

        return TryAddPirateBounty(serviceId, bounty, component);
    }

    public bool TryAddPirateBounty(EntityUid serviceId, PirateBountyPrototype bounty, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!Resolve(serviceId, ref component))
            return false;

        if (component.Bounties.Count >= component.MaxBounties)
            return false;

        _nameIdentifier.GenerateUniqueName(serviceId, PirateBountyNameIdentifierGroup, out var randomVal);
        component.Bounties.Add(new PirateBountyData(bounty, randomVal, false));
        _adminLogger.Add(LogType.Action, LogImpact.Low, $"Added pirate bounty \"{bounty.ID}\" (id:{component.TotalBounties}) to {ToPrettyString(serviceId)}");
        component.TotalBounties++;
        return true;
    }

    [PublicAPI]
    public bool TryRemovePirateBounty(EntityUid serviceId, string dataId, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!TryGetPirateBountyFromId(serviceId, dataId, out var data, component))
            return false;

        return TryRemovePirateBounty(serviceId, data.Value, component);
    }

    public bool TryRemovePirateBounty(EntityUid serviceId, PirateBountyData data, SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!Resolve(serviceId, ref component))
            return false;

        for (var i = 0; i < component.Bounties.Count; i++)
        {
            if (component.Bounties[i].Id == data.Id)
            {
                component.Bounties.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    public bool TryGetPirateBountyFromId(
        EntityUid uid,
        string id,
        [NotNullWhen(true)] out PirateBountyData? bounty,
        SectorPirateBountyDatabaseComponent? component = null)
    {
        bounty = null;
        if (!Resolve(uid, ref component))
            return false;

        foreach (var bountyData in component.Bounties)
        {
            if (bountyData.Id != id)
                continue;
            bounty = bountyData;
            break;
        }

        return bounty != null;
    }

    private bool TryOverwritePirateBountyFromId(
        EntityUid uid,
        PirateBountyData bounty,
        SectorPirateBountyDatabaseComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return false;

        for (var i = 0; i < component.Bounties.Count; i++)
        {
            if (bounty.Id == component.Bounties[i].Id)
            {
                component.Bounties[i] = bounty;
                return true;
            }
        }
        return false;
    }

    public void UpdatePirateBountyConsoles()
    {
        var query = EntityQueryEnumerator<PirateBountyConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_ui.HasUi(uid, PirateConsoleUiKey.Bounty))
                continue;
            if (!TryGetBountyDatabase(uid, out _, out var db))
                continue;

            var untilNextSkip = db.NextSkipTime - _timing.CurTime;
            _ui.SetUiState(uid, PirateConsoleUiKey.Bounty, new PirateBountyConsoleState(db.Bounties, untilNextSkip));
        }
    }

    private List<(EntityUid Entity, ContrabandPalletComponent Component)> GetContrabandPallets(EntityUid gridUid)
    {
        var pads = new List<(EntityUid, ContrabandPalletComponent)>();
        var query = AllEntityQuery<ContrabandPalletComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var comp, out var compXform))
        {
            if (compXform.ParentUid != gridUid || !compXform.Anchored)
                continue;

            pads.Add((uid, comp));
        }

        return pads;
    }

    private void OnRedeemBounty(EntityUid uid, PirateBountyRedemptionConsoleComponent component, PirateBountyRedemptionMessage args)
    {
        if (!args.Actor.Valid)
            return;

        // Component still cooling down.
        if (component.LastRedeemAttempt + _redemptionDelay > _timing.CurTime)
            return;

        if (Transform(uid).GridUid is not { } gridUid)
            return;

        if (!TryGetBountyDatabase(uid, out var serviceId, out var bountyDb))
            return;

        // 1. Separate out accepted crate and non-crate bounties. Create a tracker for non-crate bounties.
        var bountySearchState = new PirateBountyEntitySearchState();
        foreach (var bounty in bountyDb.Bounties)
        {
            if (!bounty.Accepted || !_proto.TryIndex(bounty.Bounty, out var bountyPrototype))
                continue;

            var newState = new PirateBountyState(bounty, bountyPrototype);
            foreach (var entry in bountyPrototype.Entries)
                newState.Entries[entry.Name] = 0;

            if (bountyPrototype.SpawnChest)
                bountySearchState.CrateBounties[bounty.Id] = newState;
            else
                bountySearchState.LooseObjectBounties[bounty.Id] = newState;
        }

        // 2. Iterate over bounty pads and match tagged and untagged items.
        foreach (var (palletUid, _) in GetContrabandPallets(gridUid))
        {
            foreach (var ent in _lookup.GetEntitiesIntersecting(palletUid,
                         LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate | LookupFlags.Sensors))
            {
                // Do not match anchored things (e.g. light fixtures).
                if (_xformQuery.TryGetComponent(ent, out var xform) && xform.Anchored)
                    continue;

                CheckEntityForPirateBounties(ent, ref bountySearchState);
            }
        }

        // 3. When done, note all completed bounties. Remove them from the list and spawn the reward.
        var amount = 0;
        var bountiesRemoved = false;
        var redeemedBounties = string.Empty;

        foreach (var (id, bounty) in bountySearchState.CrateBounties)
        {
            if (!TrySatisfyBounty(bounty))
                continue;

            bountiesRemoved = true;
            redeemedBounties = Loc.GetString("pirate-bounty-redemption-append", ("bounty", id), ("empty", string.IsNullOrEmpty(redeemedBounties) ? 0 : 1), ("prev", redeemedBounties));
            TryRemovePirateBounty(serviceId, id, bountyDb);
            amount += bounty.Prototype.Reward;
            ConsumeBountyEntities(bounty, Transform(args.Actor).Coordinates);
        }

        foreach (var (id, bounty) in bountySearchState.LooseObjectBounties)
        {
            if (!TrySatisfyBounty(bounty))
                continue;

            bountiesRemoved = true;
            redeemedBounties = Loc.GetString("pirate-bounty-redemption-append", ("bounty", id), ("empty", string.IsNullOrEmpty(redeemedBounties) ? 0 : 1), ("prev", redeemedBounties));
            TryRemovePirateBounty(serviceId, id, bountyDb);
            amount += bounty.Prototype.Reward;
            ConsumeBountyEntities(bounty, Transform(args.Actor).Coordinates);
        }

        if (amount > 0)
        {
            var stackUid = _stack.SpawnAtPosition(amount, "Doubloon", Transform(args.Actor).Coordinates);
            if (!_hands.TryPickupAnyHand(args.Actor, stackUid))
                _transform.SetLocalRotation(stackUid, Angle.Zero);
            _audio.PlayPvs(component.AcceptSound, uid);
            _popup.PopupEntity(Loc.GetString("pirate-bounty-redemption-success", ("bounties", redeemedBounties), ("amount", amount)), args.Actor, args.Actor);
        }
        else
        {
            _audio.PlayPvs(component.DenySound, uid);
            _popup.PopupEntity(Loc.GetString("pirate-bounty-redemption-deny"), args.Actor, args.Actor);
        }

        // Bounties removed, restore database list.
        if (bountiesRemoved)
            FillPirateBountyDatabase(serviceId, bountyDb);

        component.LastRedeemAttempt = _timing.CurTime;
    }

    private static bool TrySatisfyBounty(PirateBountyState bounty)
    {
        foreach (var entry in bounty.Prototype.Entries)
        {
            if (!bounty.Entries.TryGetValue(entry.Name, out var count) || entry.Amount > count)
                return false;
        }

        return true;
    }

    private void ConsumeBountyEntities(PirateBountyState bounty, EntityCoordinates dropCoordinates)
    {
        // Split off excess stack units before deleting anything, so stacks inside a handed-in crate are not lost.
        foreach (var (entity, amount) in bounty.Entities)
        {
            if (!TryComp<StackComponent>(entity, out var stack) || stack.Count <= amount)
                continue;

            _stack.Split(entity, stack.Count - amount, dropCoordinates, stack);
        }

        foreach (var entity in bounty.Entities.Keys)
            Del(entity);
    }

    private sealed class PirateBountyState
    {
        public readonly PirateBountyData Data;
        public readonly PirateBountyPrototype Prototype;
        public readonly Dictionary<EntityUid, int> Entities = new();
        public readonly Dictionary<string, int> Entries = new();
        public bool Calculating;

        public PirateBountyState(PirateBountyData data, PirateBountyPrototype prototype)
        {
            Data = data;
            Prototype = prototype;
        }
    }

    private sealed class PirateBountyEntitySearchState
    {
        public readonly HashSet<EntityUid> HandledEntities = new();
        public readonly Dictionary<string, PirateBountyState> LooseObjectBounties = new();
        public readonly Dictionary<string, PirateBountyState> CrateBounties = new();
    }

    private void CheckEntityForPirateCrateBounty(EntityUid uid, ref PirateBountyEntitySearchState state, string id)
    {
        // Sanity check: entity previously handled, this subtree is done.
        if (state.HandledEntities.Contains(uid))
            return;

        if (!state.CrateBounties.TryGetValue(id, out var bounty))
        {
            state.HandledEntities.Add(uid);
            return;
        }

        // Bounty check is already happening in a parent, return.
        if (bounty.Calculating)
        {
            state.HandledEntities.Add(uid);
            return;
        }

        if (TryComp<ContainerManagerComponent>(uid, out var containers))
        {
            bounty.Entities[uid] = 1;
            bounty.Calculating = true;

            foreach (var container in containers.Containers.Values)
            {
                foreach (var ent in container.ContainedEntities)
                {
                    // Subtree has a separate label, run check on that label.
                    if (TryComp<PirateBountyLabelComponent>(ent, out var label))
                    {
                        CheckEntityForPirateCrateBounty(ent, ref state, label.Id);
                    }
                    else
                    {
                        AdjustBountyForEntity(ent, bounty);
                        state.HandledEntities.Add(ent);
                    }
                }
            }
        }
        state.HandledEntities.Add(uid);
    }

    private void CheckEntityForPirateBounties(EntityUid uid, ref PirateBountyEntitySearchState state)
    {
        // Entity previously handled, this subtree is done.
        if (state.HandledEntities.Contains(uid))
            return;

        // If labelled, check contents against crate bounties.
        if (TryComp<PirateBountyLabelComponent>(uid, out var label))
        {
            CheckEntityForPirateCrateBounty(uid, ref state, label.Id);
        }
        else
        {
            // Otherwise check against non-chest bounties.
            foreach (var (_, bounty) in state.LooseObjectBounties)
            {
                if (AdjustBountyForEntity(uid, bounty))
                    break;
            }
        }

        state.HandledEntities.Add(uid);
    }

    /// <summary>
    /// Checks an object against a bounty; adjusts its state and returns true if it matches.
    /// </summary>
    private bool AdjustBountyForEntity(EntityUid target, PirateBountyState bounty)
    {
        foreach (var entry in bounty.Prototype.Entries)
        {
            // Entry already fulfilled, skip this entity.
            if (bounty.Entries.TryGetValue(entry.Name, out var existing) && existing >= entry.Amount)
                continue;

            if (!TryComp<PirateBountyItemComponent>(target, out var targetBounty) || targetBounty.ID != entry.ID)
                continue;

            var needed = entry.Amount - existing;
            var taken = 1;
            if (TryComp<StackComponent>(target, out var stack))
                taken = Math.Min(needed, stack.Count);

            bounty.Entries[entry.Name] = existing + taken;
            bounty.Entities[target] = taken;
            return true;
        }

        return false;
    }
}
