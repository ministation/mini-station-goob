// SPDX-FileCopyrightText: 2026 tgstation contributors
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Client.UserInterface;
using Content.Shared.CCVar;
using Content.Shared.UserInterface;
using NUnit.Framework;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Tests.Client.UserInterface;

/// <summary>
/// UI stylesheets (including the context menu, e.g. AlternativeVerb "Follow") must use the selected
/// ui.font_style. Markup bold/italic on pixel styles keeps its Noto Sans fallback for papers.
/// </summary>
[TestFixture]
[TestOf(typeof(UiFontStackManager))]
public sealed class UiFontStackManagerTest : ContentUnitTest
{
    private const string NotoRegular = "/Fonts/NotoSans/NotoSans-Regular.ttf";
    private const string NotoBold = "/Fonts/NotoSans/NotoSans-Bold.ttf";
    private const string NotoItalic = "/Fonts/NotoSans/NotoSans-Italic.ttf";
    private const string NotoBoldItalic = "/Fonts/NotoSans/NotoSans-BoldItalic.ttf";

    private static readonly (string Id, string Regular, string Bold, string Mono)[] PixelStyles =
    [
        ("EpilepsySans", "/Fonts/_Mini/Epilepsy Sans/EpilepsySans.ttf", "/Fonts/_Mini/Epilepsy Sans/EpilepsySansBold.ttf", "/Fonts/_Mini/Epilepsy Sans/EpilepsySans.ttf"),
        ("Cozette", "/Fonts/_Mini/Cozette/CozetteVector.ttf", "/Fonts/_Mini/Cozette/CozetteVectorBold.ttf", "/Fonts/_Mini/Cozette/CozetteVector.ttf"),
        ("Grand9K", "/Fonts/_CorvaxGoob/Grand9KCyrillic/Grand9KPixelCyrillic.ttf", "/Fonts/_CorvaxGoob/Grand9KCyrillic/Grand9KPixelCyrillic.ttf", "/Fonts/_CorvaxGoob/Grand9KCyrillic/Grand9KPixelCyrillic.ttf"),
        ("Pixeloid", "/Fonts/_Mini/Pixeloid/PixeloidSans.ttf", "/Fonts/_Mini/Pixeloid/PixeloidSans-Bold.ttf", "/Fonts/_Mini/Pixeloid/PixeloidMono.ttf"),
    ];

    private IPrototypeManager _prototypes = default!;
    private IConfigurationManager _cfg = default!;
    private UiFontStackManager _fonts = default!;

    protected override void OverrideIoC()
    {
        base.OverrideIoC();
        IoCManager.Instance!.Register<IUiFontStackManager, UiFontStackManager>();
    }

    [OneTimeSetUp]
    public void SetUp()
    {
        IoCManager.Resolve<ISerializationManager>().Initialize();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _prototypes.Initialize();
        _prototypes.LoadString(ReadFontStylesYaml());
        _prototypes.ResolveResults();

        _cfg = IoCManager.Resolve<IConfigurationManager>();
        // ui.font_style is CLIENTONLY; server-side unit tests do not register it automatically.
        _cfg.RegisterCVar<string>(CCVars.UiFontStyle.Name, "Cozette");
        _fonts = (UiFontStackManager) IoCManager.Resolve<IUiFontStackManager>();
        _fonts.Initialize();
    }

    [Test]
    public void UiStackUsesSelectedPixelFont()
    {
        foreach (var (id, regular, bold, mono) in PixelStyles)
        {
            _cfg.SetCVar(CCVars.UiFontStyle, id);
            Assert.Multiple(() =>
            {
                Assert.That(_fonts.ResolvePrimaryPath("Regular", false), Is.EqualTo(regular), id);
                Assert.That(_fonts.ResolvePrimaryPath("Bold", false), Is.EqualTo(bold), id);
                Assert.That(_fonts.ResolvePrimaryPath("Italic", false), Is.EqualTo(regular), id);
                Assert.That(_fonts.ResolvePrimaryPath("BoldItalic", false), Is.EqualTo(bold), id);
                Assert.That(_fonts.ResolvePrimaryPath("Bold", true), Is.EqualTo(bold), id);
                Assert.That(_fonts.ResolvePrimaryPath("Mono-Regular", false), Is.EqualTo(mono), id);
            });
        }
    }

    [Test]
    public void MarkupStackFallsBackToNotoOnlyForMissingFaces()
    {
        foreach (var (id, regular, bold, mono) in PixelStyles)
        {
            _cfg.SetCVar(CCVars.UiFontStyle, id);
            var markupBold = id == "Grand9K" ? NotoBold : bold;
            Assert.Multiple(() =>
            {
                Assert.That(_fonts.ResolvePrimaryPath("Regular", false, true), Is.EqualTo(regular), id);
                Assert.That(_fonts.ResolvePrimaryPath("Mono-Regular", false, true), Is.EqualTo(mono), id);
                Assert.That(_fonts.ResolvePrimaryPath("Italic", false, true), Is.EqualTo(NotoItalic), id);
                Assert.That(_fonts.ResolvePrimaryPath("BoldItalic", false, true), Is.EqualTo(NotoBoldItalic), id);
                Assert.That(_fonts.ResolvePrimaryPath("Bold", false, true), Is.EqualTo(markupBold), id);
                Assert.That(_fonts.ResolvePrimaryPath("Bold", true, true), Is.EqualTo(markupBold), id);
            });
        }
    }

    [Test]
    public void DefaultStyleKeepsNotoFaces()
    {
        _cfg.SetCVar(CCVars.UiFontStyle, "Default");

        Assert.Multiple(() =>
        {
            Assert.That(_fonts.ResolvePrimaryPath("Regular", false), Is.EqualTo(NotoRegular));
            Assert.That(_fonts.ResolvePrimaryPath("Bold", false), Is.EqualTo(NotoBold));
            Assert.That(_fonts.ResolvePrimaryPath("Italic", false), Is.EqualTo(NotoItalic));
            Assert.That(_fonts.ResolvePrimaryPath("BoldItalic", false), Is.EqualTo(NotoBoldItalic));
            Assert.That(_fonts.ResolvePrimaryPath("Italic", false, true), Is.EqualTo(NotoItalic));
            Assert.That(_fonts.ResolvePrimaryPath("Regular", false, true), Is.EqualTo(NotoRegular));
            Assert.That(_fonts.ResolvePrimaryPath("Mono-Regular", false, true),
                Is.EqualTo("/EngineFonts/NotoSans/NotoSansMono-Regular.ttf"));
        });
    }

    [Test]
    public void PixelStylePrototypesOnlyReferenceTheirOwnFonts()
    {
        var styles = _prototypes.EnumeratePrototypes<UiFontStylePrototype>().ToList();
        Assert.That(styles.Select(s => s.ID), Is.EquivalentTo(new[] { "Default", "EpilepsySans", "Cozette", "Grand9K", "Pixeloid" }));

        foreach (var style in styles.Where(s => s.ID != "Default"))
        {
            Assert.Multiple(() =>
            {
                Assert.That(style.ResolveItalic(), Does.Not.Contain("/Fonts/NotoSans/"), style.ID);
                Assert.That(style.ResolveBold(), Does.Not.Contain("/Fonts/NotoSans/"), style.ID);
                Assert.That(style.ResolveBoldItalic(), Does.Not.Contain("/Fonts/NotoSans/"), style.ID);
                Assert.That(style.ResolveDisplayRegular(), Does.Not.Contain("/Fonts/NotoSans/"), style.ID);
                Assert.That(style.ResolveDisplayBold(), Does.Not.Contain("/Fonts/NotoSans/"), style.ID);
            });
        }
    }

    private static string ReadFontStylesYaml()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null)
        {
            var path = Path.Combine(dir.FullName, "Resources", "Prototypes", "_Mini", "ui_font_styles.yml");
            if (File.Exists(path))
                return File.ReadAllText(path);
            dir = dir.Parent;
        }

        Assert.Fail("Could not find Resources/Prototypes/_Mini/ui_font_styles.yml above the test directory.");
        return string.Empty;
    }
}
