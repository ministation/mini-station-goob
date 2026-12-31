// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using Content.Client._Mini.Payroll;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client.Message;

public static class RichTextLabelExt
{
    // Mirrors RichTextLabel's default whitelist plus Mini's inline credit icon.
    private static readonly Type[] AllowedTags =
    [
        typeof(BoldItalicTag),
        typeof(BoldTag),
        typeof(BulletTag),
        typeof(ColorTag),
        typeof(HeadingTag),
        typeof(ItalicTag),
        typeof(CreditTag),
    ];


     /// <summary>
     /// Sets the labels markup.
     /// </summary>
     /// <remarks>
     /// Invalid markup will cause exceptions to be thrown. Don't use this for user input!
     /// </remarks>
    public static RichTextLabel SetMarkup(this RichTextLabel label, string markup, Color? defaultColor = null)
    {
        label.SetMessage(FormattedMessage.FromMarkupOrThrow(markup), AllowedTags, defaultColor);
        return label;
    }

     /// <summary>
     /// Sets the labels markup.<br/>
     /// Uses <c>FormatedMessage.FromMarkupPermissive</c> which treats invalid markup as text.
     /// </summary>
    public static RichTextLabel SetMarkupPermissive(this RichTextLabel label, string markup, Color? defaultColor = null)
    {
        label.SetMessage(FormattedMessage.FromMarkupPermissive(markup), AllowedTags, defaultColor);
        return label;
    }
}
