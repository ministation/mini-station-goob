// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Content.Shared._NF.Shuttles.Events;
using Content.Shared._Mini.TypanWar;

namespace Content.Shared.Shuttles.BUIStates;

[Serializable, NetSerializable]
public sealed class NavInterfaceState
{
    public float MaxRange;

    /// <summary>
    /// The relevant coordinates to base the radar around.
    /// </summary>
    public NetCoordinates? Coordinates;

    /// <summary>
    /// The relevant rotation to rotate the angle around.
    /// </summary>
    public Angle? Angle;

    public Dictionary<NetEntity, List<DockingPortState>> Docks;

    public bool RotateWithEntity = true;

    /// <summary>
    /// Goobstation
    /// </summary>
    public bool RotateWithEye = false;

    // Frontier fields

    /// <summary>
    /// Custom display names for network port buttons.
    /// Key is the port ID, value is the display name.
    /// </summary>
    public Dictionary<string, string> NetworkPortNames;

    /// <summary>
    /// Frontier - the state of the shuttle's inertial dampeners
    /// </summary>
    public InertiaDampeningMode DampeningMode;

    /// <summary>
    /// Frontier: settable maximum IFF range
    /// </summary>
    public float? MaxIffRange = null;

    /// <summary>
    /// Frontier: settable coordinate visibility
    /// </summary>
    public bool HideCoords = false;

    // End Frontier fields

    /// <summary>
    /// Sector mode: side of the observer. When <see cref="SectorRadarActive"/> is true,
    /// grids belonging to another side are hidden from this radar.
    /// </summary>
    public TypanWarSide? ObserverSide;

    /// <summary>
    /// Sector mode: long-range station and distress markers visible to this observer.
    /// </summary>
    public List<SectorNavMarker> SectorMarkers = new();

    /// <summary>
    /// Sector mode: enables side filtering and long-range markers.
    /// </summary>
    public bool SectorRadarActive;

    /// <summary>
    /// Sector mode: current zone of the observer shown as a small radar label.
    /// Null outside the regular sector round or on maps without station anchors.
    /// </summary>
    public SectorZoneKind? SectorZone;

    /// <summary>
    /// Sector mode: dashed zone boundaries visible to this observer.
    /// </summary>
    public List<SectorZoneCircle> SectorZoneCircles = new();

    /// <summary>
    /// Sector mode: whether this observer is a pirate and may see the pirate outpost.
    /// </summary>
    public bool ObserverIsPirate;

    public NavInterfaceState(
        float maxRange,
        NetCoordinates? coordinates,
        Angle? angle,
        Dictionary<NetEntity, List<DockingPortState>> docks,
        InertiaDampeningMode dampeningMode, // Frontier
        Dictionary<string, string>? networkPortNames = null)
    {
        MaxRange = maxRange;
        Coordinates = coordinates;
        Angle = angle;
        Docks = docks;
        DampeningMode = dampeningMode; // Frontier
        NetworkPortNames = networkPortNames ?? new Dictionary<string, string>();
    }
}

[Serializable, NetSerializable]
public enum RadarConsoleUiKey : byte
{
    Key
}
