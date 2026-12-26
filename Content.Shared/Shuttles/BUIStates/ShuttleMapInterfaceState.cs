// SPDX-License-Identifier: MIT

using Content.Shared.Shuttles.Systems;
using Content.Shared.Shuttles.UI.MapObjects;
using Content.Shared.Timing;
using Robust.Shared.Serialization;
using Content.Shared._Mini.TypanWar;

namespace Content.Shared.Shuttles.BUIStates;

/// <summary>
/// Handles BUI data for Map screen.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShuttleMapInterfaceState
{
    /// <summary>
    /// The current FTL state.
    /// </summary>
    public readonly FTLState FTLState;

    /// <summary>
    /// When the current FTL state starts and ends.
    /// </summary>
    public StartEndTime FTLTime;

    public List<ShuttleBeaconObject> Destinations;

    public List<ShuttleExclusionObject> Exclusions;

    /// <summary>
    /// Sector mode: side of the observer, used to hide other stations on the map.
    /// </summary>
    public TypanWarSide? ObserverSide;

    /// <summary>
    /// Sector mode: hides stations belonging to another side.
    /// </summary>
    public bool SectorRadarActive;

    /// <summary>
    /// Sector mode: dashed zone boundaries visible to this observer.
    /// </summary>
    public List<SectorZoneCircle> SectorZoneCircles = new();

    /// <summary>
    /// Sector mode: whether this observer is a pirate and may see the pirate outpost.
    /// </summary>
    public bool ObserverIsPirate;

    public ShuttleMapInterfaceState(
        FTLState ftlState,
        StartEndTime ftlTime,
        List<ShuttleBeaconObject> destinations,
        List<ShuttleExclusionObject> exclusions)
    {
        FTLState = ftlState;
        FTLTime = ftlTime;
        Destinations = destinations;
        Exclusions = exclusions;
    }
}
