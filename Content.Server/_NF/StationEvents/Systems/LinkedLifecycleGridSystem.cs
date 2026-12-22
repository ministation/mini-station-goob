// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Shared.Vehicles;
using Content.Server._NF.StationEvents.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Server.Physics;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._NF.StationEvents.Systems;

/// <summary>
/// Keeps grids split from an event grid tied to it and safely removes players from grids that are about to be deleted.
/// </summary>
public sealed partial class LinkedLifecycleGridSystem : EntitySystem
{
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LinkedLifecycleGridParentComponent, GridSplitEvent>(OnParentSplit);
        SubscribeLocalEvent<LinkedLifecycleGridChildComponent, GridSplitEvent>(OnChildSplit);
        SubscribeLocalEvent<LinkedLifecycleGridParentComponent, ComponentRemove>(OnMasterRemoved);
    }

    private void OnParentSplit(EntityUid uid, LinkedLifecycleGridParentComponent component, ref GridSplitEvent args)
    {
        LinkSplitGrids(uid, ref args);
    }

    private void OnChildSplit(EntityUid uid, LinkedLifecycleGridChildComponent component, ref GridSplitEvent args)
    {
        LinkSplitGrids(component.LinkedUid, ref args);
    }

    private void LinkSplitGrids(EntityUid target, ref GridSplitEvent args)
    {
        if (!TryComp(target, out LinkedLifecycleGridParentComponent? master))
            return;

        foreach (var grid in args.NewGrids)
        {
            if (grid == target)
                continue;

            var comp = EnsureComp<LinkedLifecycleGridChildComponent>(grid);
            comp.LinkedUid = target;
            master.LinkedEntities.Add(grid);
        }
    }

    private void OnMasterRemoved(EntityUid uid, LinkedLifecycleGridParentComponent component, ref ComponentRemove args)
    {
        // Somebody removed our component, but the entity lives on, so do not destroy the grids.
        if (MetaData(uid).EntityLifeStage < EntityLifeStage.Terminating)
            return;

        foreach (var entity in component.LinkedEntities)
            UnparentPlayersFromGrid(entity, true);
    }

    private (EntityUid, TransformComponent) GetParentToReparent(EntityUid uid, TransformComponent xform)
    {
        if (TryComp(xform.ParentUid, out TransformComponent? parentXform)
            && TryComp<VehicleComponent>(xform.ParentUid, out var vehicle)
            && vehicle.Driver == uid
            && parentXform.MapUid != null)
        {
            return (xform.ParentUid, parentXform);
        }

        if (TryComp<MechPilotComponent>(uid, out var mechPilot)
            && TryComp(mechPilot.Mech, out TransformComponent? mechXform)
            && mechXform.MapUid != null)
        {
            return (mechPilot.Mech, mechXform);
        }

        return (uid, xform);
    }

    /// <summary>
    /// Returns entities that must be moved off a grid before it is deleted.
    /// Covers player-controlled mobs, mobs with a mind, vehicles and mechs, and pulled entities.
    /// </summary>
    public List<(Entity<TransformComponent> Entity, EntityUid MapUid, Vector2 MapPosition)> GetEntitiesToReparent(EntityUid grid)
    {
        var reparentEntities = new List<(Entity<TransformComponent> Entity, EntityUid MapUid, Vector2 MapPosition)>();
        var handled = new HashSet<EntityUid>();

        void TryAdd(EntityUid mobUid, TransformComponent xform)
        {
            if (xform.GridUid != grid || xform.MapUid == null)
                return;

            var (targetUid, targetXform) = GetParentToReparent(mobUid, xform);
            if (targetXform.MapUid is not { } mapUid || !handled.Add(targetUid))
                return;

            reparentEntities.Add(((targetUid, targetXform), mapUid, _transform.GetWorldPosition(targetXform)));
            HandlePulledEntity(targetUid, ref reparentEntities, handled);
        }

        // Anything directly controlled by a player.
        var actorQuery = AllEntityQuery<ActorComponent, TransformComponent>();
        while (actorQuery.MoveNext(out var uid, out _, out var xform))
            TryAdd(uid, xform);

        // Humanoids with a mind, including SSD bodies and non-player-controlled roles.
        var humanoidQuery = AllEntityQuery<HumanoidAppearanceComponent, MindContainerComponent, TransformComponent>();
        while (humanoidQuery.MoveNext(out var uid, out _, out var mind, out var xform))
        {
            if (_mind.GetMind(uid, mind) == null)
                continue;

            TryAdd(uid, xform);
        }

        // Other occupied mind containers, such as pets or drones.
        var mindQuery = AllEntityQuery<MindContainerComponent, TransformComponent>();
        while (mindQuery.MoveNext(out var uid, out var mind, out var xform))
        {
            if (_mind.GetMind(uid, mind) == null)
                continue;

            TryAdd(uid, xform);
        }

        return reparentEntities;
    }

    private void HandlePulledEntity(
        EntityUid uid,
        ref List<(Entity<TransformComponent> Entity, EntityUid MapUid, Vector2 MapPosition)> listToReparent,
        HashSet<EntityUid> handled)
    {
        if (!TryComp<PullerComponent>(uid, out var puller) || puller.Pulling is not EntityUid pulled)
            return;

        if (!TryComp(pulled, out TransformComponent? pulledXform) || pulledXform.MapUid is not { } pulledMapUid)
            return;

        if (!handled.Add(pulled))
            return;

        listToReparent.Add(((pulled, pulledXform), pulledMapUid, _transform.GetWorldPosition(pulledXform)));
    }

    /// <summary>
    /// Deletes a grid while moving every player character (and what they pull or ride) to the map safely.
    /// </summary>
    public void UnparentPlayersFromGrid(EntityUid grid, bool deleteGrid, bool ignoreLifeStage = false)
    {
        if (!ignoreLifeStage && TerminatingOrDeleted(grid))
            return;

        var reparentEntities = GetEntitiesToReparent(grid);

        foreach (var target in reparentEntities)
        {
            if (Transform(target.Entity).MapID == MapId.Nullspace)
                continue;

            _transform.DetachEntity(target.Entity.Owner, target.Entity.Comp);
        }

        // Deletion has to happen before grid traversal re-parents players.
        if (deleteGrid)
            Del(grid);

        foreach (var target in reparentEntities)
        {
            if (Transform(target.Entity).MapID != MapId.Nullspace)
                continue;

            _transform.SetCoordinates(target.Entity.Owner, new EntityCoordinates(target.MapUid, target.MapPosition));
        }
    }
}

