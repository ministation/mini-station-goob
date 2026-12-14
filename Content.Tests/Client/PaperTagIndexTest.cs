// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Paper.UI;
using NUnit.Framework;

namespace Content.Tests.Client.Paper;

/// <summary>
/// Paper tag handlers name their buttons "tag_index" in document order; the index has to survive
/// any order of clicks, so it must be read back from the button name instead of counted by text.
/// </summary>
[TestFixture]
[TestOf(typeof(PaperWindow))]
public sealed class PaperTagIndexTest
{
    [Test]
    [TestCase("form_0", "form_", true, 0)]
    [TestCase("form_12", "form_", true, 12)]
    [TestCase("signature_1", "signature_", true, 1)]
    [TestCase("check_3", "check_", true, 3)]
    [TestCase("form_", "form_", false, 0)]
    [TestCase("formx_1", "form_", false, 0)]
    [TestCase(null, "form_", false, 0)]
    public void TryGetTagIndexReadsButtonNumber(string buttonName, string prefix, bool expected, int expectedIndex)
    {
        Assert.That(PaperWindow.TryGetTagIndex(buttonName, prefix, out var index), Is.EqualTo(expected));
        Assert.That(index, Is.EqualTo(expectedIndex));
    }
}
