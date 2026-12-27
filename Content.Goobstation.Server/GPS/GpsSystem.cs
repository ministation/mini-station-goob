// SPDX-FileCopyrightText: 2026 Goob Station Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Pinpointer;
using Content.Server._Mini.TypanWar;
using Content.Goobstation.Shared.GPS;
using Content.Goobstation.Shared.GPS.Components;
using System.Linq;
using Content.Goobstation.Common.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.GPS;

public sealed partial class GpsSystem : SharedGpsSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SectorExpeditionSystem _sector = default!;

    public float UpdateRate { get; private set; } = 1f;

    private float _updateTimer;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GPSComponent, MapInitEvent>(OnGpsInit);
        SubscribeLocalEvent<GPSComponent, BoundUIOpenedEvent>(OnGpsUiOpened);
        Subs.CVar(_config, GoobCVars.GpsUpdateRate, f => UpdateRate = f, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _updateTimer += frameTime;
        if (_updateTimer < UpdateRate)
            return;

        _updateTimer -= UpdateRate;

        var activeGpsQuery = AllEntityQuery<GPSComponent, ActiveUserInterfaceComponent, TransformComponent>();

        while (activeGpsQuery.MoveNext(out var uid, out var gps, out _, out var xform))
        {
            EntityUid? actor = null;
            foreach (var viewer in UiSystem.GetActors(uid, GpsUiKey.Key))
            {
                actor = viewer;
                break;
            }

            gps.GpsEntries = GetGpsEntries(uid, xform.MapID, actor);
            DirtyField(uid, gps, nameof(GPSComponent.GpsEntries));

            if (gps.TrackedEntity is not { } tracked)
                continue;

            gps.TrackedEntity = tracked;
            DirtyField(uid, gps, nameof(GPSComponent.TrackedEntity));
        }
    }

    private void OnGpsInit(EntityUid uid, GPSComponent component, MapInitEvent args)
    {
        if (string.IsNullOrWhiteSpace(component.GpsName))
            component.GpsName = "GPS-" + _random.Next(1000, 9999);
    }

    private void OnGpsUiOpened(Entity<GPSComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!Equals(args.UiKey, GpsUiKey.Key))
            return;

        // Refresh on open so entries cached while the UI was closed never leak to a new observer.
        ent.Comp.GpsEntries = GetGpsEntries(ent.Owner, _transform.GetMapCoordinates(ent.Owner).MapId, args.Actor);
        DirtyField(ent.Owner, ent.Comp, nameof(GPSComponent.GpsEntries));
    }

    private List<GpsEntry> GetGpsEntries(EntityUid observer, MapId mapId, EntityUid? actor = null)
    {
        var entries = new List<GpsEntry>();
        var gpsQuery = EntityQueryEnumerator<GPSComponent, TransformComponent>();
        while (gpsQuery.MoveNext(out var otherUid, out var otherGps, out var otherTransform))
        {
            if (!otherGps.Enabled || otherUid == observer)
                continue;

            var coordinates = _transform.GetMapCoordinates(otherUid, otherTransform);
            if (coordinates.MapId != mapId || _sector.IsGpsEntryHidden(otherUid, observer, actor))
                continue;

            var displayName = string.IsNullOrEmpty(otherGps.GpsName) ? "Unknown GPS" : otherGps.GpsName;
            entries.Add(new GpsEntry(
                GetNetEntity(otherUid),
                displayName,
                MetaData(otherUid).EntityPrototype?.ID,
                otherGps.InDistress,
                Color.White,
                coordinates));
        }

        var beaconQuery = EntityQueryEnumerator<NavMapBeaconComponent, TransformComponent>();
        while (beaconQuery.MoveNext(out var beaconUid, out var beacon, out var beaconTransform))
        {
            if (!beacon.Enabled || beaconUid == observer)
                continue;

            var coordinates = _transform.GetMapCoordinates(beaconUid, beaconTransform);
            if (coordinates.MapId != mapId || _sector.IsGpsEntryHidden(beaconUid, observer, actor))
                continue;

            entries.Add(new GpsEntry(
                GetNetEntity(beaconUid),
                beacon.Text ?? "Beacon",
                MetaData(beaconUid).EntityPrototype?.ID,
                false,
                beacon.Color,
                coordinates));
        }

        return entries;
    }
}
