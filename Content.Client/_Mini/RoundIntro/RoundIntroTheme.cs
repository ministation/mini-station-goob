// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;

namespace Content.Client._Mini.RoundIntro;

internal readonly record struct RoundIntroSpriteLayerSpec(
    string State,
    Color? Color = null,
    bool Unshaded = false);

internal sealed record RoundIntroFigureSpec(
    string? Jumpsuit = null,
    string? OuterClothing = null,
    string? Head = null,
    string? Mask = null,
    string? Eyes = null,
    string? Gloves = null,
    string? Shoes = null,
    string? HeldItem = null,
    Color? HeldToggleColor = null,
    string? SpriteRsi = null,
    RoundIntroSpriteLayerSpec[]? SpriteLayers = null,
    float ScaleMultiplier = 2.0f);

internal readonly record struct RoundIntroRoleVisual(
    Color BeamColor,
    Color BeamCenterColor,
    Color TitleColor,
    Color GlowColor,
    string? TitleLocKey = null,
    RoundIntroFigureSpec? Figure = null);

/// <summary>
///     Maps crew and antagonist prototype IDs to saturated Among Us ribbon colors, title colors, and 2x background figures.
/// </summary>
internal static class RoundIntroTheme
{
    private static readonly Color RedBeam = Color.FromHex("#DC1424");
    private static readonly Color RedCenter = Color.FromHex("#FF2E3C");
    private static readonly Color RedTitle = Color.FromHex("#FF3342");
    private static readonly Color RedGlow = Color.FromHex("#C81020");

    private static readonly Color PurpleBeam = Color.FromHex("#8C2EFF");
    private static readonly Color PurpleCenter = Color.FromHex("#B366FF");
    private static readonly Color PurpleTitle = Color.FromHex("#B870FF");
    private static readonly Color PurpleGlow = Color.FromHex("#7A1FF0");

    private static readonly Color NeutralBeam = Color.FromHex("#5E6B7D");
    private static readonly Color NeutralCenter = Color.FromHex("#8896AA");
    private static readonly Color NeutralTitle = Color.FromHex("#B8C4D4");
    private static readonly Color NeutralGlow = Color.FromHex("#4B5768");

    private static readonly RoundIntroFigureSpec SyndicateFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitOperative",
        OuterClothing: "ClothingOuterCoatSyndieCap",
        Mask: "ClothingMaskGasSyndicate",
        Eyes: "ClothingEyesGlassesSunglasses",
        Gloves: "ClothingHandsGlovesColorBlack",
        Shoes: "ClothingShoesBootsJack",
        HeldItem: "EnergySword",
        HeldToggleColor: Color.FromHex("#FFB0B6"));

    private static readonly RoundIntroFigureSpec SpyFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitLawyerBlack",
        OuterClothing: "ClothingOuterCoatDetectiveLoadoutGrey",
        Head: "ClothingHeadHatFedoraGrey",
        Eyes: "ClothingEyesGlassesSunglasses",
        Gloves: "ClothingHandsGlovesColorBlack",
        Shoes: "ClothingShoesBootsJack",
        HeldItem: "CameraBug");

    private static readonly RoundIntroFigureSpec HereticFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitColorBlack",
        OuterClothing: "ClothingOuterArmorHeretic",
        Head: "ClothingHeadHatHoodHeretic",
        Gloves: "ClothingHandsGlovesColorBlack",
        Shoes: "ClothingShoesBootsJack",
        HeldItem: "HereticBladeBlade");

    private static readonly RoundIntroFigureSpec WizardFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitColorBlack",
        OuterClothing: "ClothingOuterWizardViolet",
        Head: "ClothingHeadHatVioletwizard",
        Shoes: "ClothingShoesBootsJack",
        HeldItem: "WeaponStaffHealing");

    private static readonly RoundIntroFigureSpec ThiefFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitColorBlack",
        OuterClothing: "ClothingOuterHoodieBlack",
        Head: "ClothingHeadHatHoodChaplainHood",
        Mask: "ClothingMaskNeckGaiter",
        Gloves: "ThievingGloves",
        Shoes: "ClothingShoesBootsJack");

    private static readonly RoundIntroFigureSpec BlobFigure = new(
        SpriteRsi: "/Textures/_Goobstation/Blob/Mobs/blob.rsi",
        SpriteLayers:
        [
            new RoundIntroSpriteLayerSpec("blob_core", Color.FromHex("#F5CF38")),
            new RoundIntroSpriteLayerSpec("blob_core_glow", Color.FromHex("#FFF2A6"), Unshaded: true),
        ],
        ScaleMultiplier: 1.45f);

    private static readonly RoundIntroFigureSpec PirateFigure = new(
        Jumpsuit: "ClothingUniformJumpsuitPirate",
        OuterClothing: "ClothingOuterCoatPirate",
        Head: "ClothingHeadHatPirate",
        Eyes: "ClothingEyesGlassesSunglasses",
        Gloves: "ClothingHandsGlovesColorBlack",
        Shoes: "ClothingShoesBootsLaceup",
        HeldItem: "EnergyCutlass",
        HeldToggleColor: Color.FromHex("#FFE28A"));

    internal static readonly RoundIntroRoleVisual Crew = new(
        Color.FromHex("#22B2FF"),
        Color.FromHex("#38CCFF"),
        Color.FromHex("#38CCFF"),
        Color.FromHex("#1594E6"));

    /// <summary>
    ///     Used by the round end screen, colored like the opening crawl that follows it.
    /// </summary>
    internal static readonly RoundIntroRoleVisual RoundEnd = new(
        Color.FromHex("#B08928"),
        Color.FromHex("#FFC933"),
        Color.FromHex("#FFE81F"),
        Color.FromHex("#A87800"));

    internal static RoundIntroRoleVisual Resolve(ProtoId<AntagPrototype>? antagonist)
    {
        if (antagonist is not { } antagId)
            return Crew;

        return antagId.Id switch
        {
            "Traitor" or "TraitorSleeper" => new RoundIntroRoleVisual(
                RedBeam, RedCenter, RedTitle, RedGlow,
                TitleLocKey: "mini-round-intro-traitor",
                Figure: SyndicateFigure),

            "Spy" => new RoundIntroRoleVisual(
                RedBeam, RedCenter, RedTitle, RedGlow,
                TitleLocKey: "mini-round-intro-spy",
                Figure: SpyFigure),

            "Heretic" => new RoundIntroRoleVisual(
                Color.FromHex("#1ED866"),
                Color.FromHex("#36EE7E"),
                Color.FromHex("#36EE7E"),
                Color.FromHex("#15B854"),
                TitleLocKey: "mini-round-intro-heretic",
                Figure: HereticFigure),

            "Wizard" => new RoundIntroRoleVisual(
                PurpleBeam, PurpleCenter, PurpleTitle, PurpleGlow,
                TitleLocKey: "mini-round-intro-wizard",
                Figure: WizardFigure),

            "Apprentice" => new RoundIntroRoleVisual(
                PurpleBeam, PurpleCenter, PurpleTitle, PurpleGlow,
                Figure: WizardFigure),

            "Thief" => new RoundIntroRoleVisual(
                Color.FromHex("#687990"),
                Color.FromHex("#9FB0C7"),
                Color.FromHex("#A9BAD0"),
                Color.FromHex("#55667D"),
                TitleLocKey: "mini-round-intro-thief",
                Figure: ThiefFigure),

            "Blob" => new RoundIntroRoleVisual(
                Color.FromHex("#E6B40A"),
                Color.FromHex("#F5CF38"),
                Color.FromHex("#F5CF38"),
                Color.FromHex("#CC9E00"),
                TitleLocKey: "mini-round-intro-blob",
                Figure: BlobFigure),

            "Nukeops" or "NukeopsMedic" or "NukeopsCommander" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralCenter, NeutralTitle, NeutralGlow,
                Figure: SyndicateFigure),

            "NFPirate" or "NFPirateCaptain" or "NFPirateFirstMate" => new RoundIntroRoleVisual(
                Color.FromHex("#B8860B"),
                Color.FromHex("#F6CE64"),
                Color.FromHex("#F6CE64"),
                Color.FromHex("#8A6508"),
                TitleLocKey: "mini-round-intro-pirate",
                Figure: PirateFigure),

            _ => new RoundIntroRoleVisual(NeutralBeam, NeutralCenter, NeutralTitle, NeutralGlow),
        };
    }
}
