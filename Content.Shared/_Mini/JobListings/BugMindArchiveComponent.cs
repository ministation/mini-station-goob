// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.JobListings;

/// <summary>
/// A list of offices the traitor has bugged. This component is stored on their mind.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BugMindArchiveComponent : Component
{
    /// <summary>
    /// The ids of the offices which have been bugged, matching <see cref="BugOfficeConditionComponent.Office"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public HashSet<string> BuggedOffices = new();
}
