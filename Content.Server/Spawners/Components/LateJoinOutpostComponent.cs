// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Spawners.Components;

/// <summary>
/// Marks an outpost grid that late joiners can choose as a spawn location.
/// </summary>
[RegisterComponent]
public sealed partial class LateJoinOutpostComponent : Component
{
    /// <summary>Name shown in the late join station list.</summary>
    [DataField(required: true)]
    public LocId Name = string.Empty;

    /// <summary>
    /// Preview icon shown next to the outpost in the late join list.
    /// RSI state paths (for example /Textures/Structures/Wallmounts/flags.rsi/NT_flag.png) are drawn as that state.
    /// </summary>
    [DataField]
    public ResPath? Icon;

    /// <summary>Jobs that can spawn on this outpost.</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();

    /// <summary>
    /// Advertised slot limits for outpost jobs; jobs without an entry use the owning station's slots.
    /// For jobs that do not exist on the owning station, these counts are the outpost's own slot pool
    /// and are consumed when a player joins as that job.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, int> JobCounts = new();
}
