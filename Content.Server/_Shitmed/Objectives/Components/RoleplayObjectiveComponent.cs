// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Objectives.Systems;

namespace Content.Server._Shitmed.Objectives.Components;

/// <summary>
///     Objective doesn't have a completion objective. Purely exists as a fancier roleplay prompt. Greentext by default.
/// </summary>
[RegisterComponent]
public sealed partial class RoleplayObjectiveComponent : Component
{
    /// <summary>
    ///     Progress reported while the round is active. Roleplay objectives have no
    ///     measurable completion condition, so they default to being complete.
    ///     Set this to 0 for prompts that should start incomplete.
    /// </summary>
    [DataField]
    public float Progress = 1f;
}