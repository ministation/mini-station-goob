// SPDX-License-Identifier: MIT

using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server.Shuttles.Components;

/// <summary>
/// Given priority when considering where to dock.
/// </summary>
[RegisterComponent]
public sealed partial class PriorityDockComponent : Component
{
    /// <summary>
    /// Tag to match on the docking request, if this dock is to be prioritised.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite),
     DataField("tag")]
    public ProtoId<TagPrototype>? Tag;

    /// <summary>
    /// Additional tags matched by this dock. Used by shared transit docks that serve more than one bus route.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite),
     DataField("tags")]
    public List<ProtoId<TagPrototype>> Tags = new();

    public bool Matches(string? tag)
    {
        if (tag == null)
            return false;
        if (Tag?.Id == tag)
            return true;
        foreach (var other in Tags)
        {
            if (other.Id == tag)
                return true;
        }
        return false;
    }
}
