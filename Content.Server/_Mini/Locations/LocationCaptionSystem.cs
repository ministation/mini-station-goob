// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Mini.TypanWar;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.Locations;
using Content.Shared._Mini.TypanWar;
using Content.Shared.GameTicking;
using Content.Shared.Station.Components;
using Robust.Server.Player;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Mini.Locations;

/// <summary>
///     Shows a location caption to a player when they cross the deflector shield of a station or outpost,
///     and a zone caption when the sector zone changes without crossing a shield.
/// </summary>
public sealed class LocationCaptionSystem : EntitySystem
{
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SectorExpeditionSystem _sector = default!;
    [Dependency] private readonly SectorZoneSystem _zone = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly Dictionary<ICommonSession, (EntityUid Entity, LocationRef? Location, SectorZoneKind? Zone)> _last = new();
    private readonly List<ICommonSession> _stale = new();

    private readonly record struct LocationRef(EntityUid Grid, bool Outpost);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _last.Clear());
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        foreach (var session in _player.Sessions)
        {
            if (session.AttachedEntity is not { Valid: true } entity)
                continue;

            var location = FindLocation(entity);
            var zone = _zone.GetZone(entity);
            if (!_last.TryGetValue(session, out var state) || state.Entity != entity)
            {
                // The first sighting of a mob is the baseline: the round intro already announces its station.
                _last[session] = (entity, location, zone);
                continue;
            }

            if (state.Location == location)
            {
                if (state.Zone == zone)
                    continue;

                _last[session] = (entity, location, zone);
                // Zone captions belong to the regular sector round only.
                if (zone is { } changedZone && _sector.IsSectorActive)
                    RaiseNetworkEvent(ZoneCaption(changedZone), session);
                continue;
            }

            _last[session] = (entity, location, zone);
            if (location is { } shield)
            {
                if (TryResolveLocation(shield.Grid, out _, out var name, shield.Outpost) &&
                    !string.IsNullOrWhiteSpace(name))
                {
                    RaiseNetworkEvent(new LocationCaptionEvent(name), session);
                }
                continue;
            }

            // Left a shield in one step, for example by FTL: announce the new zone instead of a location.
            if (zone is { } leftZone && state.Zone != leftZone && _sector.IsSectorActive)
                RaiseNetworkEvent(ZoneCaption(leftZone), session);
        }

        _stale.Clear();
        foreach (var (session, state) in _last)
        {
            if (session.AttachedEntity != state.Entity)
                _stale.Add(session);
        }

        foreach (var session in _stale)
            _last.Remove(session);
    }

    private LocationCaptionEvent ZoneCaption(SectorZoneKind zone) => new(
        Loc.GetString(SectorZoneStyles.TitleLoc(zone)),
        Loc.GetString(SectorZoneStyles.DescriptionLoc(zone)),
        SectorZoneStyles.GetColor(zone));

    /// <summary>
    ///     Finds the station or outpost shield containing the entity. Ship shields are ignored:
    ///     they belong to shuttles rather than to a location.
    /// </summary>
    private LocationRef? FindLocation(EntityUid entity)
    {
        if (!TryComp(entity, out TransformComponent? xform) || xform.MapID == MapId.Nullspace)
            return null;

        var position = _transform.GetWorldPosition(xform);
        LocationRef? best = null;
        var bestRadius = float.MaxValue;

        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out var grid, out var shield, out var gridXform))
        {
            // The caption marks the location boundary even while the shield is unpowered.
            if (shield.ShuttleTier > 0 || shield.Radius <= 0f || gridXform.MapID != xform.MapID)
                continue;

            // The pirate outpost must not reveal itself to anyone except pirates.
            if (shield.Pirate && !_sector.IsPirateObserver(entity))
                continue;

            if (shield.Radius >= bestRadius)
                continue;

            var center = Vector2.Transform(shield.Center, _transform.GetWorldMatrix(gridXform));
            if (Vector2.DistanceSquared(position, center) > shield.Radius * shield.Radius)
                continue;

            if (!TryResolveLocation(grid, out _, out _, shield.Outpost))
                continue;

            best = new LocationRef(grid, shield.Outpost);
            bestRadius = shield.Radius;
        }

        return best;
    }

    /// <summary>
    ///     Resolves the location shown for the given grid. Only station and outpost grids resolve;
    ///     shuttles, ruins, debris and other grids return false.
    /// </summary>
    public bool TryResolveLocation(EntityUid grid, out EntityUid location, out string name, bool outpost = false)
    {
        location = EntityUid.Invalid;
        name = string.Empty;

        if (!TryComp<StationMemberComponent>(grid, out var member))
            return false;

        if (outpost || HasComp<LateJoinOutpostComponent>(grid))
        {
            location = grid;

            if (TryComp<LateJoinOutpostComponent>(grid, out var lateJoin) &&
                !string.IsNullOrWhiteSpace(lateJoin.Name))
            {
                name = Loc.GetString(lateJoin.Name);
                if (!string.IsNullOrWhiteSpace(name))
                    return true;

                name = string.Empty;
            }

            if (TryComp(grid, out MetaDataComponent? outpostMeta) &&
                !string.IsNullOrWhiteSpace(outpostMeta.EntityName))
            {
                name = outpostMeta.EntityName;
                return true;
            }

            name = Loc.GetString("location-caption-unnamed-outpost");
            return true;
        }

        if (member.Station == EntityUid.Invalid)
            return false;

        location = member.Station;
        if (TryComp(member.Station, out MetaDataComponent? stationMeta) &&
            !string.IsNullOrWhiteSpace(stationMeta.EntityName))
        {
            name = stationMeta.EntityName;
            return true;
        }

        if (TryComp(grid, out MetaDataComponent? gridMeta) && !string.IsNullOrWhiteSpace(gridMeta.EntityName))
        {
            name = gridMeta.EntityName;
            return true;
        }

        name = Loc.GetString("location-caption-unnamed-station");
        return true;
    }
}
