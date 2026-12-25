// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.Objectives.Systems;

namespace Content.Server._Mini.Objectives.Components;

[RegisterComponent, Access(typeof(ResearchDiskConditionSystem))]
public sealed partial class ResearchDiskConditionComponent : Component
{
    [DataField]
    public int MinTechnologyCount = 18;

    [DataField]
    public int MaxTechnologyCount = 30;

    [DataField]
    public int RequiredTechnologyCount;

    [DataField(required: true)]
    public LocId ObjectiveText;

    [DataField(required: true)]
    public LocId DescriptionText;
}
