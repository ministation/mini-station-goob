// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.RegularExpressions;
using Content.Server.Administration;
using NUnit.Framework;

namespace Content.Tests.Server.Administration;

[TestFixture]
public sealed class AHelpWebhookFormatterTest
{
    private const string Esc = "\u001b";
    private const string Reset = Esc + "[0m";
    private const string SponsorName = "[color=#b4e07e][bold]Nick[/bold][/color]";

    [Test]
    public void SponsorLineUsesAnsiBlock()
    {
        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(SponsorName, out var ansiName), Is.True);

        var line = AHelpWebhookFormatter.FormatAnsiLine(
            ":inbox_tray:",
            "00:12:34",
            null,
            null,
            ansiName,
            "привет",
            colonAfterName: true,
            maxLength: 3000);

        var expected = "```ansi\n📥 " + Esc + "[1m00:12:34" + Reset + " " + Esc + "[1;92mNick" + Reset + ": привет\n```";
        Assert.That(line, Is.EqualTo(expected));
        Assert.That(line, Does.Not.Contain("[color="));
        Assert.That(line, Does.Not.Contain("[bold]"));
        Assert.That(line, Does.Not.Contain("#b4e07e"));
    }

    [Test]
    [TestCase(1, 92)]
    [TestCase(2, 37)]
    [TestCase(3, 93)]
    [TestCase(4, 95)]
    [TestCase(5, 91)]
    public void SponsorColorsMapToAnsiPalette(int level, int ansiColor)
    {
        var sender = $"[color={SponsorColor.GetColorForNickname(level)}][bold]Nick[/bold][/color]";

        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(sender, out var ansiName), Is.True);
        Assert.That(ansiName, Is.EqualTo(Esc + $"[1;{ansiColor}mNick" + Reset));
    }

    [Test]
    [TestCase("Player")]
    [TestCase("Player\\[1\\]")]
    [TestCase("\\[color=red]Player\\[/color]")]
    [TestCase("Nick[D]")]
    public void PlainNamesKeepMarkdownPath(string sender)
    {
        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(sender, out _), Is.False);
    }

    [Test]
    public void EscapesFenceBreakersAndEscControlsInMessage()
    {
        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(SponsorName, out var ansiName), Is.True);

        var line = AHelpWebhookFormatter.FormatAnsiLine(
            ":inbox_tray:",
            null,
            null,
            null,
            ansiName,
            "hi```there" + Esc + "[31mred",
            colonAfterName: true,
            maxLength: 3000);

        Assert.That(line, Does.StartWith("```ansi\n"));
        Assert.That(line, Does.EndWith("\n```"));
        Assert.That(CountOccurrences(line, "```"), Is.EqualTo(2));
        Assert.That(line.Contains(Esc + "[31m"), Is.False);
        Assert.That(StripAnsi(line), Does.Contain("hi'''there[31mred"));
    }

    [Test]
    public void LongMessageTruncatedInsideFence()
    {
        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(SponsorName, out var ansiName), Is.True);

        var line = AHelpWebhookFormatter.FormatAnsiLine(
            ":inbox_tray:",
            null,
            null,
            null,
            ansiName,
            new string('a', 500),
            colonAfterName: true,
            maxLength: 120);

        Assert.That(line.Length, Is.LessThanOrEqualTo(120));
        Assert.That(line, Does.StartWith("```ansi\n"));
        Assert.That(line, Does.EndWith("\n```"));
        Assert.That(StripAnsi(line), Does.EndWith("(too long)\n```"));
    }

    [Test]
    public void KeepsBoldStatusAndFallbackIcon()
    {
        Assert.That(AHelpWebhookFormatter.TryFormatAnsiName(SponsorName, out var ansiName), Is.True);

        var line = AHelpWebhookFormatter.FormatAnsiLine(
            ":sos:",
            null,
            "(Без звука)",
            null,
            ansiName,
            "help",
            colonAfterName: true,
            maxLength: 3000);

        var expected = "```ansi\n🆘 " + Esc + "[1m(Без звука)" + Reset + " " + Esc + "[1;92mNick" + Reset + ": help\n```";
        Assert.That(line, Is.EqualTo(expected));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, System.StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }

    private static string StripAnsi(string text)
    {
        return Regex.Replace(text, "\u001b\\[[0-9;]*m", string.Empty);
    }
}
