// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.JobListings;

/// <summary>
/// A listening device that must be planted near a head of staff's office to complete a bug side job.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BugComponent : Component
{
    /// <summary>
    /// The beacon prototype marking the office this bug should be planted in.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId? TargetBeacon;

    /// <summary>
    /// An id used to store this office in the traitor's <see cref="BugMindArchiveComponent"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public string? Office;

    /// <summary>
    /// Localised name of the office, used for examine text.
    /// </summary>
    [DataField, AutoNetworkedField]
    public LocId? OfficeName;

    /// <summary>
    /// How close the bug must be planted to the office beacon.
    /// </summary>
    [DataField]
    public float Radius = 5f;

    /// <summary>
    /// The mind that gets credit for planting this bug.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Mind;
}
