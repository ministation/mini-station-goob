// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._CorvaxGoob.StationGoal;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Typan.StationGoal;

[RegisterComponent]
public sealed partial class TypanStationGoalObjectiveComponent : Component
{
    [DataField]
    public ProtoId<StationGoalPrototype> GoalId;
}
