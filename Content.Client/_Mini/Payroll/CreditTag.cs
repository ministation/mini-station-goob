// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._Mini.Payroll;

/// <summary>
/// Inline credit icon for rich text: <c>[credit/]</c>.
/// </summary>
[UsedImplicitly] // Registered automatically by MarkupTagManager via reflection.
public sealed class CreditTag : IMarkupTagHandler
{
    public const string TagName = "credit";
    // Compact inline icon: keep cargo, PTL and round-end lines close to normal text height.
    private const float InlineIconSize = 20f;

    public string Name => TagName;

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        if (node.Closing)
        {
            control = null;
            return false;
        }

        control = new CreditIcon(InlineIconSize);
        return true;
    }
}
