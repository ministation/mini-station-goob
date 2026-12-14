// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.UserInterface.RichText;
using Robust.Client.UserInterface.RichText;

namespace Content.Client.RichText;

/// <summary>
/// Contains rules for what markup tags are allowed to be used by players.
/// </summary>
public static class UserFormattableTags
{
    /// <summary>
    /// The basic set of "rich text" formatting tags that shouldn't cause any issues.
    /// Limit user rich text to these by default.
    /// </summary>
    public static readonly Type[] BaseAllowedTags =
    [
        // These are the Content handlers that override the engine ones by name:
        // the allowed list is compared by exact type, so it has to name them.
        typeof(UiBoldItalicTag),
        typeof(UiBoldTag),
        typeof(BulletTag),
        typeof(ColorTag),
        typeof(HeadingTag),
        typeof(UiItalicTag),
        typeof(MonoTag),
        // Starlight paperwork edit
        typeof(FormTagHandler), //
        typeof(SignatureTagHandler),
        typeof(CheckTagHandler)
        // Starlight paperwork end
    ];
}
