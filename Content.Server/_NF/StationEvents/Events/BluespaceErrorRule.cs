// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._NF.StationEvents.Components;
using Content.Server._NF.StationEvents.Systems;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared.GameTicking.Components;
using Content.Shared.Gravity;
using Content.Shared.Shuttles.Components;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Server._NF.StationEvents.Events;

/// <summary>
/// Spawns bluespace grids around the station for a limited time and safely removes them when the event ends.
/// </summary>
public sealed partial class BluespaceErrorRule : StationEventSystem<BluespaceErrorRuleComponent>
{
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly MetaDataSystem _metadata = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly LinkedLifecycleGridSystem _linkedLifecycleGrid = default!;
    [Dependency] private readonly GameTicker _ticker = default!;

    protected override void Started(EntityUid uid, BluespaceErrorRuleComponent component, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, component, gameRule, args);

        if (!_map.TryGetMap(_ticker.DefaultMap, out var mapUid))
        {
            Log.Error("Bluespace error event could not find the default map");
            return;
        }

        var spawnCoords = new EntityCoordinates(mapUid.Value, Vector2.Zero);

        // Load grids on a dummy map first, then FTL them to the event location.
        _map.CreateMap(out var mapId);
        try
        {
            foreach (var group in component.Groups.Values)
            {
                var count = _random.Next(group.MinCount, group.MaxCount + 1);

                for (var i = 0; i < count; i++)
                {
                    if (group.MinimumDistance > 0f)
                        spawnCoords = spawnCoords.WithPosition(_random.NextVector2(group.MinimumDistance, group.MaximumDistance));

                    if (!TryGridSpawn(spawnCoords, uid, mapId, group, out var spawned))
                        continue;

                    if (group.NameLoc.Count > 0)
                        _metadata.SetEntityName(spawned, Loc.GetString(_random.Pick(group.NameLoc)));

                    if (group.NameWarp)
                        SyncWarpPointsToGrid(spawned, Name(spawned));

                    EntityManager.AddComponents(spawned, group.AddComponents);

                    // Components added after map init do not notify gravity listeners, so push the state explicitly.
                    if (TryComp<GravityComponent>(spawned, out var gravity) && gravity.Enabled)
                    {
                        var gravityEv = new GravityChangedEvent(spawned, true);
                        RaiseLocalEvent(ref gravityEv);
                    }

                    // ForceAnchor equivalent: FTL needs a dynamic grid, anchor it afterwards.
                    if (component.AnchorAfterWarp)
                        _shuttle.Disable(spawned);

                    component.GridsUid.Add(spawned);
                }
            }
        }
        finally
        {
            if (_map.MapExists(mapId))
                _map.DeleteMap(mapId);
        }
    }

    private bool TryGridSpawn(
        EntityCoordinates spawnCoords,
        EntityUid stationUid,
        MapId mapId,
        BluespaceGridSpawnGroup group,
        out EntityUid spawned)
    {
        spawned = EntityUid.Invalid;

        if (group.Paths.Count == 0)
        {
            Log.Error("Found no paths for bluespace grid spawn");
            return false;
        }

        var path = _random.Pick(group.Paths);

        if (!_loader.TryLoadGrid(mapId, path, out var grid))
        {
            Log.Error($"Error loading bluespace grid for {ToPrettyString(stationUid)} / {path}");
            return false;
        }

        var gridUid = grid.Value.Owner;

        if (HasComp<ShuttleComponent>(gridUid))
        {
            if (!_shuttle.TryFTLProximity(gridUid, spawnCoords))
            {
                Log.Error($"Failed to FTL bluespace grid {ToPrettyString(gridUid)} / {path}");
                return false;
            }
        }
        else
        {
            _transform.SetCoordinates(gridUid, spawnCoords);
        }

        if (group.NameGrid)
        {
            var name = path.FilenameWithoutExtension;
            _metadata.SetEntityName(gridUid, name);
        }

        spawned = gridUid;
        return true;
    }

    private void SyncWarpPointsToGrid(EntityUid gridUid, string gridName)
    {
        var query = AllEntityQuery<WarpPointComponent, TransformComponent>();
        while (query.MoveNext(out _, out var warp, out var xform))
        {
            if (xform.GridUid != gridUid)
                continue;

            warp.Location = gridName;
        }
    }

    protected override void Ended(EntityUid uid, BluespaceErrorRuleComponent component, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, component, gameRule, args);

        foreach (var gridUid in component.GridsUid)
        {
            if (TerminatingOrDeleted(gridUid))
                continue;

            _linkedLifecycleGrid.UnparentPlayersFromGrid(gridUid, component.DeleteGridsOnEnd);
        }

        component.GridsUid.Clear();
    }
}
