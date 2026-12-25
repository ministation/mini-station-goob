// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Contraband.Components;

[RegisterComponent]
public sealed partial class ContrabandPalletConsoleComponent : Component
{
    /// <summary>
    /// Stack prototype paid out for sold contraband. The same id is used as the
    /// currency key in ContrabandComponent.TurnInValues.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField("cashType", serverOnly: true)]
    public ProtoId<StackPrototype> RewardType = "Doubloon";

    [ViewVariables(VVAccess.ReadWrite), DataField(serverOnly: true)]
    public string Faction = "Pirates";

    /// <summary>
    /// Prefix for the console localization strings.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite), DataField]
    public string LocStringPrefix = string.Empty;
}
