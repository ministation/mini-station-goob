// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared.Chemistry.Reagent;

/// <summary>
/// Overrides the color of one reagent instance, e.g. to tint slime blood by its slime color.
/// </summary>
[ImplicitDataDefinitionForInheritors, Serializable, NetSerializable]
public sealed partial class ReagentColorData : ReagentData
{
    [DataField]
    public Color Color = Robust.Shared.Maths.Color.White;

    public override ReagentData Clone()
    {
        return new ReagentColorData
        {
            Color = Color,
        };
    }

    public override bool Equals(ReagentData? other)
    {
        return other is ReagentColorData colorData && Color.Equals(colorData.Color);
    }

    public override int GetHashCode()
    {
        return Color.GetHashCode();
    }
}
