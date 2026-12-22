// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using Robust.Shared.Utility;

namespace Content.Server.Administration;

/// <summary>
/// Formats ahelp lines for the Discord webhook. Discord has no inline text colors,
/// so a line for a sender with SS14 color/bold markup becomes a one-line ANSI code block;
/// plain senders keep the original markdown line.
/// </summary>
public static class AHelpWebhookFormatter
{
    private const string Esc = "\u001b";
    private const string Reset = Esc + "[0m";
    private const string TooLongSuffix = "... " + Esc + "[1m(too long)" + Reset;
    private const string FenceOpen = "```ansi\n";
    private const string FenceClose = "\n```";

    // Hex colors from SponsorColor.GetColorForNickname mapped to the closest 16-color ANSI codes.
    private static readonly Dictionary<string, int> AnsiColorByHex = new(StringComparer.OrdinalIgnoreCase)
    {
        ["#b4e07e"] = 92, // level 1: light green
        ["#bebaba"] = 37, // level 2: light gray
        ["#e0ad47"] = 93, // level 3: gold
        ["#a86ed7"] = 95, // level 4: purple
        ["#e78459"] = 91, // level 5: salmon/orange
        ["#ffffff"] = 97,
    };

    private static readonly Dictionary<string, string> IconByShortcode = new(StringComparer.Ordinal)
    {
        [":inbox_tray:"] = "📥",
        [":outbox_tray:"] = "📤",
        [":sos:"] = "🆘",
        [":information_source:"] = "ℹ️",
        [":green_circle:"] = "🟢",
        [":red_circle:"] = "🔴",
        [":no_entry:"] = "⛔",
        [":question:"] = "❓",
    };

    /// <summary>
    /// Converts a sender name with SS14 markup (e.g. sponsor color+bold) to an ANSI-styled string.
    /// Returns false for plain names so the regular markdown webhook line stays untouched.
    /// </summary>
    public static bool TryFormatAnsiName(string markup, out string ansiName)
    {
        ansiName = string.Empty;
        if (!FormattedMessage.TryFromMarkup(markup, out var formatted, out _))
            return false;

        var hasStyleTag = false;
        foreach (var node in formatted)
        {
            if (node.Name is "color" or "bold")
            {
                hasStyleTag = true;
                break;
            }
        }

        if (!hasStyleTag)
            return false;

        var sb = new StringBuilder();
        var colors = new Stack<string?>();
        var bolds = new Stack<bool>();
        string? color = null;
        var bold = false;

        foreach (var node in formatted)
        {
            if (node.IsPlainText)
            {
                var text = node.Value.StringValue;
                if (string.IsNullOrEmpty(text))
                    continue;

                var hasColor = color != null;
                if (bold || hasColor)
                {
                    sb.Append(Esc).Append('[');
                    if (bold)
                        sb.Append('1');
                    if (color != null)
                    {
                        if (bold)
                            sb.Append(';');
                        sb.Append(AnsiColorForHex(color));
                    }
                    sb.Append('m');
                }

                sb.Append(EscapeCodeBlockText(text));

                if (bold || hasColor)
                    sb.Append(Reset);
                continue;
            }

            if (node.Name == "color")
            {
                if (node.Closing)
                {
                    if (colors.Count > 0)
                        color = colors.Pop();
                }
                else
                {
                    colors.Push(color);
                    color = TryReadColor(node);
                }
            }
            else if (node.Name == "bold")
            {
                if (node.Closing)
                {
                    if (bolds.Count > 0)
                        bold = bolds.Pop();
                }
                else
                {
                    bolds.Push(bold);
                    bold = true;
                }
            }
        }

        ansiName = sb.ToString();
        return true;
    }

    /// <summary>
    /// Builds a one-line ANSI code block for a styled sender. Other webhook lines stay markdown,
    /// because Discord code blocks are block-level and an inline ANSI fragment would break the line.
    /// </summary>
    public static string FormatAnsiLine(
        string? icon,
        string? roundTime,
        string? status,
        string? discordPrefix,
        string ansiName,
        string message,
        bool colonAfterName,
        int maxLength)
    {
        var prefix = new StringBuilder();
        if (!string.IsNullOrEmpty(icon))
            prefix.Append(IconToUnicode(icon)).Append(' ');
        if (!string.IsNullOrEmpty(roundTime))
            prefix.Append(Esc).Append("[1m").Append(EscapeCodeBlockText(roundTime)).Append(Reset).Append(' ');
        if (!string.IsNullOrEmpty(status))
            prefix.Append(Esc).Append("[1m").Append(EscapeCodeBlockText(status)).Append(Reset).Append(' ');
        if (!string.IsNullOrEmpty(discordPrefix))
            prefix.Append(Esc).Append("[1m").Append(EscapeCodeBlockText(discordPrefix)).Append(Reset).Append(' ');
        prefix.Append(ansiName);
        prefix.Append(colonAfterName ? ": " : " ");

        var body = EscapeCodeBlockText(message);
        var maxBody = maxLength - FenceOpen.Length - prefix.Length - FenceClose.Length;
        if (maxBody < 0)
            maxBody = 0;

        if (body.Length > maxBody)
        {
            var cut = Math.Max(0, maxBody - TooLongSuffix.Length);
            if (cut > 0 && char.IsHighSurrogate(body[cut - 1]))
                cut--;
            body = body[..cut] + TooLongSuffix;
        }

        return FenceOpen + prefix + body + FenceClose;
    }

    /// <summary>
    /// Escapes text placed inside the ```ansi block: backtick runs must not close the fence,
    /// and raw ESC characters must not inject ANSI sequences.
    /// </summary>
    public static string EscapeCodeBlockText(string text)
    {
        return text
            .Replace("\u001b", string.Empty)
            .Replace("```", "'''");
    }

    private static string? TryReadColor(MarkupNode node)
    {
        if (node.Value.TryGetColor(out var color) && color is not null)
            return color.Value.ToHexNoAlpha();

        if (node.Value.TryGetString(out var raw))
        {
            if (Color.TryFromHex(raw, out var hex))
                return hex.ToHexNoAlpha();
            if (Color.TryFromName(raw, out var named))
                return named.ToHexNoAlpha();
        }

        return null;
    }

    private static int AnsiColorForHex(string hex)
    {
        return AnsiColorByHex.TryGetValue(hex, out var ansi) ? ansi : 37;
    }

    private static string IconToUnicode(string icon)
    {
        return IconByShortcode.TryGetValue(icon, out var unicode) ? unicode : icon;
    }
}
