// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._Funkystation.UserInterface.RichText;
using Content.Client._Mini.Payroll;
using Robust.Client.UserInterface.RichText;

namespace Content.Client.Examine;

public sealed partial class ExamineSystem
{
    private static readonly Type[] ExamineTooltipTags =
    [
        typeof(BoldItalicTag),
        typeof(BoldTag),
        typeof(BulletTag),
        typeof(ColorTag),
        typeof(HeadingTag),
        typeof(ItalicTag),
        typeof(RadioChannelColorTag),
        typeof(CreditTag),
    ];
}
