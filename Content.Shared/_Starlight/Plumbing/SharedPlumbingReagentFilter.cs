using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Plumbing;

/// <summary>
///     UI key for the plumbing filter interface.
/// </summary>
[Serializable, NetSerializable]
public enum PlumbingReagentFilterUiKey : byte
{
    Key,
}

/// <summary>
///     State sent to the client to update the filter UI.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlumbingReagentFilterBoundUserInterfaceState : BoundUserInterfaceState
{
    /// <summary>
    ///     The reagent IDs currently being filtered.
    /// </summary>
    public HashSet<string> FilteredReagents { get; }

    /// <summary>
    ///     Whether the filter is enabled.
    /// </summary>
    public bool Enabled { get; }

    public PlumbingReagentFilterBoundUserInterfaceState(HashSet<string> filteredReagents, bool enabled)
    {
        FilteredReagents = filteredReagents;
        Enabled = enabled;
    }
}

/// <summary>
///     Message to toggle the filter on/off.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlumbingReagentFilterToggleMessage : BoundUserInterfaceMessage
{
    public bool Enabled { get; }

    public PlumbingReagentFilterToggleMessage(bool enabled)
    {
        Enabled = enabled;
    }
}

/// <summary>
///     Message to add a reagent to the filter list.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlumbingReagentFilterAddReagentMessage : BoundUserInterfaceMessage
{
    public string ReagentId { get; }

    public PlumbingReagentFilterAddReagentMessage(string reagentId)
    {
        ReagentId = reagentId;
    }
}

/// <summary>
///     Message to remove a reagent from the filter list.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlumbingReagentFilterRemoveReagentMessage : BoundUserInterfaceMessage
{
    public string ReagentId { get; }

    public PlumbingReagentFilterRemoveReagentMessage(string reagentId)
    {
        ReagentId = reagentId;
    }
}

/// <summary>
///     Message to clear all filtered reagents.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlumbingReagentFilterClearMessage : BoundUserInterfaceMessage;
