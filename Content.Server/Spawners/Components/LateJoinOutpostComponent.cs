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

    /// <summary>Small preview image shown next to the outpost in the late join list.</summary>
    [DataField]
    public ResPath? Icon;

    /// <summary>Jobs that can spawn on this outpost.</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();
}