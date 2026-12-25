// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;

namespace Content.Shared.Trigger.Components.Triggers;

/// <summary>
/// Triggers when the entity is overlapped for the specified duration.
/// The user is the entity that passes the time threshold while colliding.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TriggerOnTimedCollideComponent : BaseTriggerOnXComponent
{
    /// <summary>
    /// The time an entity has to collide until the trigger is activated.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Threshold = TimeSpan.FromSeconds(1);

    /// <summary>
    /// A collection of entities that are currently colliding with this, and their own unique accumulator.
    /// </summary>
    /// <remarks>
    /// Runtime collision state only: entity keys can point at non-savable mobs and turn into duplicate "invalid"
    /// keys during map saves, so it is not serialized (physics refills it after load).
    /// </remarks>
    [AutoNetworkedField]
    public Dictionary<EntityUid, TimeSpan> Colliding = new();
}
