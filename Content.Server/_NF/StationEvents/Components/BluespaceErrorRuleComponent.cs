// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._NF.StationEvents.Events;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._NF.StationEvents.Components;

[RegisterComponent, Access(typeof(BluespaceErrorRule))]
public sealed partial class BluespaceErrorRuleComponent : Component
{
    /// <summary>
    /// Groups of grids to spawn, keyed by an arbitrary identifier from YAML.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<string, BluespaceGridSpawnGroup> Groups = new();

    /// <summary>
    /// Grids spawned by this event. Set at runtime and cleaned up when the event ends.
    /// </summary>
    public List<EntityUid> GridsUid = new();

    /// <summary>
    /// If true, spawned grids are anchored after FTL.
    /// </summary>
    [DataField]
    public bool AnchorAfterWarp = true;

    /// <summary>
    /// If true, spawned grids are deleted when the event ends.
    /// </summary>
    [DataField]
    public bool DeleteGridsOnEnd = true;
}

[DataRecord]
public sealed partial class BluespaceGridSpawnGroup
{
    /// <summary>
    /// Map files that can be chosen to spawn.
    /// </summary>
    public List<ResPath> Paths = new();

    public float MinimumDistance { get; }
    public float MaximumDistance { get; }

    /// <summary>
    /// Localized grid names. A random one is used if present.
    /// </summary>
    public List<LocId> NameLoc { get; } = new();

    public int MinCount { get; set; } = 1;
    public int MaxCount { get; set; } = 1;

    /// <summary>
    /// Components added to every spawned grid.
    /// </summary>
    public ComponentRegistry AddComponents { get; set; } = new();

    /// <summary>
    /// Name the grid after the map file when no localized name is provided.
    /// </summary>
    public bool NameGrid { get; set; } = true;

    /// <summary>
    /// Set warp point locations on the spawned grid to the grid name.
    /// </summary>
    public bool NameWarp { get; set; } = true;
}

