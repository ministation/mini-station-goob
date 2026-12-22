// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.FixedPoint;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;

namespace Content.Shared.Chemistry.Components;

public sealed partial class Solution
{
    /// <summary>
    /// Gets the color of one reagent instance, honoring a per-reagent <see cref="ReagentColorData"/> override.
    /// </summary>
    public static Color GetReagentColor(ReagentId reagent, ReagentPrototype proto, bool puddle = false)
    {
        var color = puddle ? proto.PuddleColor ?? proto.SubstanceColor : proto.SubstanceColor;

        var data = reagent.Data;
        if (data == null)
            return color;

        foreach (var item in data)
        {
            if (item is ReagentColorData colorData)
                return colorData.Color;
        }

        return color;
    }

    public Color GetPuddleColorWithout(IPrototypeManager? protoMan, params ProtoId<ReagentPrototype>[] without)
    {
        if (Volume == FixedPoint2.Zero)
            return Color.Transparent;

        IoCManager.Resolve(ref protoMan);

        Color mixColor = default;
        var runningTotalQuantity = FixedPoint2.New(0);
        var first = true;

        foreach (var (reagent, quantity) in Contents)
        {
            if (Array.IndexOf(without, reagent.Prototype) >= 0)
                continue;

            runningTotalQuantity += quantity;

            if (!protoMan.TryIndex(reagent.Prototype, out ReagentPrototype? proto))
                continue;

            var color = GetReagentColor(reagent, proto, puddle: true);

            if (first)
            {
                first = false;
                mixColor = color;
                continue;
            }

            var interpolateValue = quantity.Float() / runningTotalQuantity.Float();
            mixColor = Color.InterpolateBetween(mixColor, color, interpolateValue);
        }

        return mixColor;
    }
}
