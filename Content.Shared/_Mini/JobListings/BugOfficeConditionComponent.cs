// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Pinpointer;
using Robust.Shared.Prototypes;

namespace Content.Shared._Mini.JobListings;

/// <summary>
/// An objective to plant a bug near a specific head of staff's office beacon.
/// </summary>
[RegisterComponent]
public sealed partial class BugOfficeConditionComponent : Component
{
    /// <summary>
    /// The station beacon prototype that marks the target office.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId<NavMapBeaconComponent> TargetBeacon;

    /// <summary>
    /// An id used to store this office in the traitor's <see cref="BugMindArchiveComponent"/>.
    /// </summary>
    [DataField(required: true)]
    public string Office;

    /// <summary>
    /// The localised name of the office, used for the objective and examine text.
    /// </summary>
    [DataField(required: true)]
    public LocId OfficeName;

    /// <summary>
    /// How close the bug must be planted to the office beacon.
    /// </summary>
    [DataField]
    public float Radius = 5f;

    /// <summary>
    /// The name the objective with this component will have.
    /// </summary>
    [DataField(required: true)]
    public LocId ObjectiveName;

    /// <summary>
    /// The description the objective with this component will have.
    /// </summary>
    [DataField(required: true)]
    public LocId ObjectiveDescription;

    /// <summary>
    /// The prototype of the entity this objective's icon should look like.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId IconEntity;
}
