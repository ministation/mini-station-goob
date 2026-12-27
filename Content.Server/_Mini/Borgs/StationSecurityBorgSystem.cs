// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Spawners.Components;
using Content.Server.Station.Events;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Borgs;

[RegisterComponent]
public sealed partial class StationSecurityBorgComponent : Component
{
    [DataField(required: true)] public EntProtoId Chassis;
    [DataField(required: true)] public ProtoId<JobPrototype> SecurityJob;
    [DataField(required: true)] public ProtoId<JobPrototype> BorgJob;
}

public sealed class StationSecurityBorgSystem : EntitySystem
{
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<StationSecurityBorgComponent, StationPostInitEvent>(OnStationReady);
    }

    private void OnStationReady(Entity<StationSecurityBorgComponent> station, ref StationPostInitEvent args)
    {
        // Use crew markers without consuming a job slot or assigning a mind.
        EntityCoordinates? location = null;
        var best = 0;
        var points = AllEntityQuery<SpawnPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var transform))
        {
            if (point.SpawnType is not (SpawnPointType.Job or SpawnPointType.LateJoin) ||
                _station.GetOwningStation(uid, transform) != station.Owner)
                continue;

            var priority = point.Job == station.Comp.SecurityJob ? 4 :
                point.Job == station.Comp.BorgJob ? 3 :
                point.SpawnType == SpawnPointType.Job ? 2 : 1;
            if (priority <= best)
                continue;

            location = transform.Coordinates;
            best = priority;
            if (best == 4)
                break;
        }

        if (location is { } coordinates)
            SpawnAtPosition(station.Comp.Chassis, coordinates);
        else
            Log.Warning($"No crew spawn point for security borg on {ToPrettyString(station)}");
    }
}
