// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Construction.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Content.Shared.Objectives.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Mini.JobListings;

/// <summary>
/// Handles bug side jobs: planting the bug near the target office beacon and tracking which offices the traitor has bugged.
/// The list of bugged offices is stored in the traitor's mind inside <see cref="BugMindArchiveComponent"/>.
/// </summary>
public sealed partial class BugSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private JobListingsSystem _jobs = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedObjectivesSystem _objectives = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityQuery<MindComponent> _mindQuery = default!;

    [SubscribeLocalEvent]
    private void OnAssigned(Entity<BugOfficeConditionComponent> ent, ref ObjectiveAssignedEvent args)
    {
        if (BeaconExists(ent.Comp.TargetBeacon))
            return;

        Log.Warning($"[JobListings] Bug side job {ToPrettyString(ent)} cancelled: no {ent.Comp.TargetBeacon} beacon on the map.");
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnAfterAssign(Entity<BugOfficeConditionComponent> ent, ref ObjectiveAfterAssignEvent args)
    {
        var office = Loc.GetString(ent.Comp.OfficeName);
        _metaData.SetEntityName(ent.Owner, Loc.GetString(ent.Comp.ObjectiveName, ("office", office)), args.Meta);
        _metaData.SetEntityDescription(ent.Owner, Loc.GetString(ent.Comp.ObjectiveDescription, ("office", office)), args.Meta);
        _objectives.SetIcon(ent.Owner, new SpriteSpecifier.EntityPrototype(ent.Comp.IconEntity.Id), args.Objective);
    }

    [SubscribeLocalEvent]
    private void OnGetProgress(Entity<BugOfficeConditionComponent> ent, ref ObjectiveGetProgressEvent args)
    {
        args.Progress = IsOfficeBugged(args.MindId, ent.Comp.Office) ? 1f : 0f;
    }

    [SubscribeLocalEvent]
    private void OnToolSpawned(Entity<BugComponent> ent, ref SideJobToolSpawnedEvent args)
    {
        if (!TryComp<BugOfficeConditionComponent>(args.Objective, out var condition))
            return;

        ent.Comp.TargetBeacon ??= condition.TargetBeacon;
        ent.Comp.Office ??= condition.Office;
        ent.Comp.OfficeName ??= condition.OfficeName;
        ent.Comp.Radius = condition.Radius;
        ent.Comp.Mind ??= args.Mind;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnAnchored(Entity<BugComponent> ent, ref UserAnchoredEvent args)
    {
        TryRegister(ent, args.User);
    }

    /// <summary>
    /// Lets the traitor plant the bug by using it in hand (Z) while standing near the target office.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<BugComponent> ent, ref UseInHandEvent args)
    {
        // Anchoring is server-authoritative.
        if (_net.IsClient || args.Handled || ent.Comp.TargetBeacon is null)
            return;

        args.Handled = true;

        if (!IsNearTarget(ent))
        {
            _popup.PopupClient(Loc.GetString("bug-planted-too-far"), args.User);
            return;
        }

        if (!_hands.TryDrop(args.User, ent.Owner))
            return;

        var xform = Transform(ent.Owner);
        if (!_transform.AnchorEntity(ent.Owner, xform))
        {
            _popup.PopupClient(Loc.GetString("bug-plant-failed"), args.User);
            return;
        }

        TryRegister(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<BugComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.OfficeName is not { } officeName)
            return;

        args.PushMarkup(Loc.GetString("bug-examine-target-office", ("office", Loc.GetString(officeName))));

        if (!Transform(ent).Anchored)
            return;

        var key = IsNearTarget(ent) ? "bug-examine-correct-office" : "bug-examine-incorrect-office";
        args.PushMarkup(Loc.GetString(key));
    }

    /// <summary>
    /// Registers the office as bugged if the bug is anchored near its beacon.
    /// </summary>
    private void TryRegister(Entity<BugComponent> ent, EntityUid user)
    {
        if (!Transform(ent.Owner).Anchored || ent.Comp.Office is not { } office || !IsNearTarget(ent))
            return;

        if (ent.Comp.Mind is not { } mindUid || !_mindQuery.TryComp(mindUid, out var mind))
            return;

        var archive = EnsureComp<BugMindArchiveComponent>(mindUid);
        if (!archive.BuggedOffices.Add(office))
            return;

        Dirty(mindUid, archive);
        _jobs.UpdateUi((mindUid, mind));
        _popup.PopupClient(Loc.GetString("bug-planted"), user);
    }

    private bool IsOfficeBugged(EntityUid mind, string office)
    {
        return TryComp<BugMindArchiveComponent>(mind, out var archive) && archive.BuggedOffices.Contains(office);
    }

    /// <summary>
    /// Checks that the bug is planted within <see cref="BugComponent.Radius"/> of its target beacon.
    /// </summary>
    private bool IsNearTarget(Entity<BugComponent> ent)
    {
        if (ent.Comp.TargetBeacon is not { } target)
            return false;

        var bugCoords = _transform.GetMapCoordinates(ent.Owner, Transform(ent.Owner));
        var query = AllEntityQuery<NavMapBeaconComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (Prototype(uid)?.ID != target.Id)
                continue;

            var coords = _transform.GetMapCoordinates(uid, xform);
            if (coords.MapId != bugCoords.MapId)
                continue;

            if ((coords.Position - bugCoords.Position).Length() <= ent.Comp.Radius)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Returns true if a beacon with the given prototype exists anywhere on the map.
    /// </summary>
    private bool BeaconExists(EntProtoId target)
    {
        var query = AllEntityQuery<NavMapBeaconComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (Prototype(uid)?.ID == target.Id)
                return true;
        }

        return false;
    }
}
