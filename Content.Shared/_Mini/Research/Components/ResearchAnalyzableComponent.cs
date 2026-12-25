// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Research.Components;

[RegisterComponent]
public sealed partial class ResearchAnalyzableComponent : Component
{
    [DataField]
    public Dictionary<string, List<ResearchPointAmount>> MethodPointRewards = new();

    [DataField]
    public List<string> SupportedMethods = new();

    [DataField]
    public List<string> UnlockTechnologies = new();

    [DataField]
    public List<string> RevealTechnologies = new();

    [DataField]
    public string? DiscoveryTrigger;

    [DataField]
    public List<string> ExperimentActions = new();
}
