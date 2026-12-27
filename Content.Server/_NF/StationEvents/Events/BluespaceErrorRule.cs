// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._NF.StationEvents.Components;
using Content.Server._NF.StationEvents.Systems;
using Content.Server._Mini.NtVault;
using Content.Server.GameTicking;
using Content.Server.Procedural;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.StationEvents.Events;
using Content.Shared.Dataset;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Gravity;
using Content.Shared.Procedural;
using Content.Shared.Salvage;
using Content.Shared.Shuttles.Components;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._NF.StationEvents.Events;

/// <summary>
/// Spawns bluespace grids or procedural dungeons around the station for a limited time and safely removes them when the event ends.
/// </summary>
public sealed partial class BluespaceErrorRule : StationEventSystem<BluespaceErrorRuleComponent>
{
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly DungeonSystem _dungeon = default!;
    [Dependency] private readonly MapLoaderSystem _loader = default!;
    [Dependency] private readonly MetaDataSystem _metadata = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly ShuttleSystem _shuttle = default!;
    [Dependency] private readonly SharedSalvageSystem _salvage = default!;
    [Dependency] private readonly LinkedLifecycleGridSystem _linkedLifecycleGrid = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly NtVaultProtectionSystem _vaultProtection = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundEndedEvent>(OnRoundEnded);
    }

    /// <summary>
    /// Rewards intact NT vaults while the payroll crew is still online. A vault event that is
    /// still running when the round ends would otherwise be cleared after RoundRestartCleanupEvent.
    /// </summary>
    private void OnRoundEnded(RoundEndedEvent ev)
    {
        var rules = EntityQueryEnumerator<BluespaceErrorRuleComponent>();
        while (rules.MoveNext(out _, out var rule))
        {
            foreach (var gridUid in rule.GridsUid)
            {
                if (!TerminatingOrDeleted(gridUid) && TryComp<NtVaultProtectionComponent>(gridUid, out var vault))
                    _vaultProtection.EvaluateVault(gridUid, vault);
            }
        }
    }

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
                        spawnCoords = NextSpawnCoords(spawnCoords, group);

                    EntityUid spawned;
                    var isDungeon = group.Protos.Count > 0;
                    if (isDungeon)
                    {
                        if (!TryDungeonSpawn(spawnCoords, component, group, i, out spawned))
                            continue;
                    }
                    else if (!TryGridSpawn(spawnCoords, uid, mapId, group, out spawned))
                    {
                        continue;
                    }

                    if (group.NameLoc.Count > 0)
                        _metadata.SetEntityName(spawned, Loc.GetString(_random.Pick(group.NameLoc)));
                    else if (group.NameDataset is { } nameDatasetId && _proto.TryIndex(nameDatasetId, out var dataset))
                    {
                        var gridName = group.NameDatasetType == BluespaceDatasetNameType.Verbatim
                            ? Loc.GetString(_random.Pick(dataset.Values))
                            : _salvage.GetFTLName(dataset, _random.Next());
                        _metadata.SetEntityName(spawned, gridName);
                    }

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
                    // Procedural dungeons attach their own static physics through AddComponents above.
                    if (component.AnchorAfterWarp && !isDungeon)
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

    private EntityCoordinates NextSpawnCoords(EntityCoordinates spawnCoords, BluespaceGridSpawnGroup group)
    {
        Vector2? biasDirection = null;
        if (group.SpawnBiasTarget is not null)
        {
            var targets = new List<Vector2>();
            var query = EntityQueryEnumerator<BiasTargetComponent>();
            while (query.MoveNext(out var ent, out var biasComp))
            {
                if (biasComp.id == group.SpawnBiasTarget)
                    targets.Add(_transform.GetMapCoordinates(ent).Position);
            }

            if (targets.Count > 0)
                biasDirection = Vector2.Normalize(_random.Pick(targets));
        }

        if (biasDirection is null)
            return spawnCoords.WithPosition(_random.NextVector2(group.MinimumDistance, group.MaximumDistance));

        // Spawn inside a circle centred towards the bias target, with a diameter of the distance range.
        var spawnCentre = biasDirection.Value * ((group.MaximumDistance + group.MinimumDistance) / 2);
        var radius = (group.MaximumDistance - group.MinimumDistance) / 2;
        return spawnCoords.WithPosition(spawnCentre + _random.NextVector2(radius));
    }

    private bool TryDungeonSpawn(
        EntityCoordinates spawnCoords,
        BluespaceErrorRuleComponent component,
        BluespaceGridSpawnGroup group,
        int index,
        out EntityUid spawned)
    {
        spawned = EntityUid.Invalid;

        if (group.Protos.Count <= 0)
            return false;

        // Enforce randomness with some round-robin-ish behaviour.
        var maxIndex = group.Protos.Count - (index % group.Protos.Count);
        var pick = _random.Next(maxIndex);
        var dungeonProtoId = group.Protos[pick];
        group.Protos.RemoveAt(pick);
        group.Protos.Add(dungeonProtoId);

        if (!_proto.TryIndex(dungeonProtoId, out var dungeonProto))
        {
            Log.Error($"Bluespace dungeon config {dungeonProtoId} was not found");
            return false;
        }

        _map.CreateMap(out var dungeonMapId);
        var grid = _map.CreateGridEntity(dungeonMapId);
        _transform.SetMapCoordinates(grid.Owner, new MapCoordinates(Vector2.Zero, dungeonMapId));
        _dungeon.GenerateDungeon(dungeonProto, grid.Owner, grid.Comp, Vector2i.Zero, _random.Next(), spawnCoords);

        spawned = grid.Owner;
        component.MapsUid.Add(dungeonMapId);
        return true;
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

            if (TryComp<NtVaultProtectionComponent>(gridUid, out var vault))
                _vaultProtection.EvaluateVault(gridUid, vault);

            _linkedLifecycleGrid.UnparentPlayersFromGrid(gridUid, component.DeleteGridsOnEnd);
        }

        component.GridsUid.Clear();

        // Procedural dungeons FTL onto their own maps; delete any temporary maps that are still around.
        foreach (var mapUid in component.MapsUid)
        {
            if (_map.MapExists(mapUid))
                _map.DeleteMap(mapUid);
        }

        component.MapsUid.Clear();
    }
}
