// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using System.Text;
using Content.Client.Hands.Systems;
using Content.Client.Humanoid;
using Content.Client.Items.Systems;
using Content.Client.Station;
using Content.Shared._Mini.RoundIntro;
using Content.Shared.CCVar;
using Content.Shared.Clothing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Toggleable;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Mini.RoundIntro;

/// <summary>
///     Among Us-style full-screen round introduction overlay with `#020305` cosmic backdrop,
///     crisp color ribbon lighting, 2x outfitted antagonist silhouette, wide Z-ordered colleague lineup,
///     suspense pre-reveal phase, and click-anywhere skip handling.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class RoundIntroCard : Control
{
    [Dependency] private IConfigurationManager _configuration = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resources = default!;

    internal const float MaxAnimationFrameTime = 1f / 30f;

    private const float BeamExpandDuration = 0.45f;
    private const float BeamBloomRiseDuration = 0.08f;
    private const float BeamBloomSettleDuration = 0.35f;
    private const float BeamBloomPeak = 1.60f;
    private const float TitleRevealDuration = 0.22f;
    private const float FigureRevealDuration = 0.36f;
    private const float PortraitZoomDuration = 0.48f;
    private const float ColleagueWaveStep = 0.036f;
    private const float ColleagueWaveDuration = 0.28f;
    private const float SkipHintDelay = 1.00f;
    private const float SkipHintFadeDuration = 0.45f;
    private const float SkipHintTargetAlpha = 0.32f;
    private const float TargetFigureAlpha = 0.34f;
    private const float ExitDurationSeconds = 1.00f;

    private const string UnshadedShaderId = "unshaded";

    private static readonly Vector2[] TitleGlowOffsets =
    [
        new(-3f, 0f),
        new(3f, 0f),
        new(0f, -3f),
        new(0f, 3f),
        new(-2f, -2f),
        new(2f, -2f),
        new(-2f, 2f),
        new(2f, 2f),
    ];

    private static readonly Vector2[] TitleShadowOffsets =
    [
        new(0f, 4f),
        new(-2f, 2f),
        new(2f, 2f),
        new(0f, -1f),
    ];

    private sealed class TitleTextControl : Control
    {
        private Font? _font;
        private string _text = string.Empty;
        private Color _titleColor = Color.White;
        private Color _glowColor = Color.White;
        private float _alpha;
        private float _scale = 1f;
        private float _maxWidth;

        public string Text
        {
            get => _text;
            set
            {
                if (_text == value)
                    return;

                _text = value;
                InvalidateMeasure();
            }
        }

        public TitleTextControl()
        {
            MouseFilter = MouseFilterMode.Ignore;
        }

        public void SetFont(Font font)
        {
            _font = font;
            InvalidateMeasure();
        }

        public void SetVisualState(Color titleColor, Color glowColor, float alpha, float scale, float maxWidth = 0f)
        {
            _titleColor = titleColor;
            _glowColor = glowColor;
            _alpha = Math.Clamp(alpha, 0f, 1f);
            _scale = Math.Max(0.1f, scale);
            _maxWidth = Math.Max(0f, maxWidth);
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            if (_font == null || string.IsNullOrEmpty(_text))
                return Vector2.Zero;

            var uiScale = Math.Max(0.1f, UIScale);
            var lineHeight = _font.GetLineHeight(uiScale);
            var lineWidth = 0f;
            var maxWidth = 0f;
            var totalHeight = (float) lineHeight;

            foreach (var rune in _text.EnumerateRunes())
            {
                if (rune == new Rune('\n'))
                {
                    maxWidth = MathF.Max(maxWidth, lineWidth);
                    lineWidth = 0f;
                    totalHeight += lineHeight;
                    continue;
                }

                if (_font.TryGetCharMetrics(rune, uiScale, out var metrics))
                    lineWidth += metrics.Advance;
            }

            maxWidth = MathF.Max(maxWidth, lineWidth);
            return new Vector2(maxWidth / uiScale + 16f, totalHeight / uiScale + 12f);
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_font == null || string.IsNullOrEmpty(_text) || _alpha <= 0.001f)
                return;

            var uiScale = Math.Max(0.1f, UIScale);
            var prevTransform = handle.GetTransform();
            try
            {
                var dims = handle.GetDimensions(_font, _text, uiScale);
                // Long round end headlines have to fit the viewport, so shrink the whole line if needed.
                var scale = _scale;
                if (_maxWidth > 0f && dims.X > 0.001f)
                    scale = MathF.Min(scale, MathF.Max(0.05f, _maxWidth / dims.X));
                if (MathF.Abs(scale - 1f) > 0.0005f)
                    handle.SetTransform(Matrix3x2.CreateScale(scale, PixelSize * 0.5f) * prevTransform);

                var pos = (PixelSize - dims) * 0.5f;

                var glowColor = _glowColor.WithAlpha(_alpha * 0.24f);
                foreach (var offset in TitleGlowOffsets)
                    handle.DrawString(_font, pos + offset * uiScale, _text, uiScale, glowColor);

                var shadowColor = Color.Black.WithAlpha(_alpha * 0.88f);
                foreach (var offset in TitleShadowOffsets)
                    handle.DrawString(_font, pos + offset * uiScale, _text, uiScale, shadowColor);

                handle.DrawString(_font, pos, _text, uiScale, _titleColor.WithAlpha(_alpha));
            }
            finally
            {
                handle.SetTransform(prevTransform);
            }
        }
    }

    private sealed class ColleagueSlot
    {
        public required SpriteView Sprite;
        public required int PairIndex;
        public required float SideSign;
        public required float RawScaleX;
        public required float RawScaleY;
        public required float BoundsWidth;
        public float WaveProgress;
    }

    private readonly RoundIntroTransition _backdropTransition;
    private readonly RoundIntroTransition _exitTransition;
    private readonly List<ColleagueSlot> _colleagueSlots = new();
    private readonly List<EntityUid> _colleagueDummies = new();
    private readonly List<EntityUid> _antagFigureItems = new();
    private readonly float[] _rawOffsets = new float[10];
    private readonly float[] _pairWideBoost = new float[10];
    private readonly TitleTextControl _titleText;

    private RoundIntroRoleVisual _theme = RoundIntroTheme.Crew;
    private FontResource? _boldFont;
    private FontResource? _regularFont;
    private EntityUid? _antagFigureEntity;

    private int _cachedTitleFontSize;
    private int _cachedNameFontSize;
    private int _cachedRoleFontSize;
    private int _cachedStationFontSize;
    private int _cachedSkipFontSize;

    private float _backdropAlpha;
    private float _exitAlpha = 1f;
    private float _cardElapsed;
    private float _timelineTime;
    private float _revealElapsed;
    private float _figureScale = 1f;
    private bool _roleApplied;
    private bool _revealed;
    private bool _skipOnce;
    private string _pendingTitle = string.Empty;

    public event Action? SkipRequested;

    public float BackdropAlpha => _backdropAlpha;
    public bool IsBackdropFinished => _backdropTransition.Finished;
    public bool IsRevealed => _revealed;

    internal IReadOnlyList<EntityUid> ColleagueDummies => _colleagueDummies;
    internal EntityUid? PortraitEntity => Portrait.Entity?.Owner;
    internal EntityUid? AntagFigureEntity => _antagFigureEntity;
    internal string CurrentTitleText => _titleText.Text;
    internal bool IsTitleVisible => TitleLayer.Visible;
    internal bool HasAntagFigure => AntagFigure.Entity != null && AntagFigure.Visible;
    internal Color CurrentBeamColor => _theme.BeamColor;

    internal bool DispatchTestKeyBindDown(GUIBoundKeyEventArgs args)
    {
        KeyBindDown(args);
        return args.Handled;
    }

    public RoundIntroCard()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);

        Portrait.SpriteOffset = false;
        AntagFigure.SpriteOffset = false;

        _backdropTransition = new RoundIntroTransition();
        _exitTransition = new RoundIntroTransition();

        _titleText = new TitleTextControl();
        TitleLayer.AddChild(_titleText);
        TitleLayer.Visible = false;

        LoadFontsIfAvailable();
        ApplyResponsiveTypography(1280f, 720f, force: true);
    }

    private void LoadFontsIfAvailable()
    {
        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf", out var bold))
            _boldFont = bold;
        if (_resources.TryGetResource<FontResource>("/Fonts/NotoSans/NotoSans-Regular.ttf", out var regular))
            _regularFont = regular;
    }

    public bool MotionEnabled()
    {
        return !_configuration.GetCVar(CCVars.ReducedMotion);
    }

    public bool CanAnimateExit()
    {
        return MotionEnabled();
    }

    public void StartPreFade(float durationSeconds)
    {
        _skipOnce = false;
        _exitAlpha = 1f;
        _cardElapsed = 0f;
        _backdropTransition.Start(durationSeconds, _backdropAlpha, 1f);
        if (!MotionEnabled())
            _backdropTransition.Finish();

        ApplyBackdropState();
        UpdateVisualState();
    }

    public void StartRollback(float durationSeconds)
    {
        ClearColleagues();
        ClearAntagFigure();
        Portrait.SetEntity(null);
        Portrait.Visible = false;
        TitleLayer.Visible = false;
        _titleText.Text = string.Empty;
        _pendingTitle = string.Empty;
        IdentityStack.Visible = false;
        _revealed = false;
        _roleApplied = false;

        _backdropTransition.Start(durationSeconds, _backdropAlpha, 0f);
        if (!MotionEnabled())
            _backdropTransition.Finish();

        ApplyBackdropState();
    }

    public bool AdvanceBackdrop(float frameTime)
    {
        if (_backdropTransition.Finished)
            return true;

        if (!MotionEnabled())
            _backdropTransition.Finish();
        else
            _backdropTransition.Advance(frameTime);

        ApplyBackdropState();
        return _backdropTransition.Finished;
    }

    public void ShowPreviewIdentity(string? characterName, string? stationName)
    {
        if (_roleApplied)
            return;

        CharacterName.Text = characterName ?? string.Empty;
        CharacterName.Visible = !string.IsNullOrEmpty(characterName);
        StationName.Text = stationName ?? string.Empty;
        StationName.Visible = !string.IsNullOrEmpty(stationName);
        RoleRow.Visible = false;
        IdentityStack.Visible = CharacterName.Visible || StationName.Visible;
        UpdateVisualState();
    }

    public void ApplyRoleData(RoundIntroEvent data, IPrototypeManager prototypes, SpriteSystem? sprites)
    {
        ClearColleagues();
        ClearAntagFigure();

        _roleApplied = true;
        _revealed = false;
        _timelineTime = 0f;
        _revealElapsed = 0f;
        _figureScale = 0.90f;

        _theme = RoundIntroTheme.Resolve(data.Antagonist);
        BeamBackdrop.BeamColor = _theme.BeamColor;
        BeamBackdrop.BeamCenterColor = _theme.BeamCenterColor;
        BeamBackdrop.BeamExpand = 0f;
        BeamBackdrop.BeamIntensity = 0f;
        BeamBackdrop.ShaderTime = 0f;

        // Hold title and background figure hidden until TriggerReveal fires at the impact beat.
        TitleLayer.Visible = false;
        _titleText.Text = string.Empty;
        _pendingTitle = ResolveTitleText(data, prototypes);

        if (data.Antagonist != null && _theme.Figure is { } figureSpec)
        {
            _antagFigureEntity = CreateAntagFigure(figureSpec, prototypes, sprites);
            AntagFigure.SetEntity(_antagFigureEntity);
        }
        AntagFigure.Visible = false;
        AntagFadeOverlay.Visible = false;

        CharacterName.Text = data.Name;
        CharacterName.Visible = !string.IsNullOrEmpty(data.Name);
        StationName.Text = data.Station ?? string.Empty;
        StationName.Visible = !string.IsNullOrEmpty(data.Station);

        if (data.Job is { } jobId && prototypes.TryIndex(jobId, out var job))
        {
            RoleName.Text = job.LocalizedName;

            if (sprites != null && prototypes.TryIndex(job.Icon, out var icon))
            {
                RoleIcon.Texture = sprites.Frame0(icon.Icon);
                RoleIcon.Visible = true;
            }
            else
            {
                RoleIcon.Visible = false;
            }

            RoleRow.Visible = true;
        }
        else
        {
            RoleRow.Visible = false;
        }

        IdentityStack.Visible = true;

        if (!data.LateJoin && data.Colleagues.Length > 0)
            SpawnColleagues(data.Colleagues, prototypes);

        if (!MotionEnabled())
            TriggerReveal();

        UpdateVisualState();
        InvalidateArrange();
    }

    /// <summary>
    ///     Prepares the card as the round end screen: one result line instead of the character lineup.
    /// </summary>
    public void ApplyRoundEndData(string title, string? subtitle, string? detail)
    {
        ClearColleagues();
        ClearAntagFigure();
        Portrait.SetEntity(null);
        Portrait.Visible = false;
        AntagFigure.Visible = false;
        AntagFadeOverlay.Visible = false;

        _roleApplied = true;
        _revealed = false;
        _timelineTime = 0f;
        _revealElapsed = 0f;

        _theme = RoundIntroTheme.RoundEnd;
        BeamBackdrop.BeamColor = _theme.BeamColor;
        BeamBackdrop.BeamCenterColor = _theme.BeamCenterColor;
        BeamBackdrop.BeamExpand = 0f;
        BeamBackdrop.BeamIntensity = 0f;
        BeamBackdrop.ShaderTime = 0f;

        TitleLayer.Visible = false;
        _titleText.Text = string.Empty;
        _pendingTitle = title;

        CharacterName.Text = subtitle ?? string.Empty;
        CharacterName.Visible = !string.IsNullOrEmpty(subtitle);
        StationName.Text = detail ?? string.Empty;
        StationName.Visible = !string.IsNullOrEmpty(detail);
        RoleRow.Visible = false;
        IdentityStack.Visible = CharacterName.Visible || StationName.Visible;

        if (!MotionEnabled())
            TriggerReveal();

        UpdateVisualState();
        InvalidateArrange();
    }

    public void SetPortrait(EntityUid? entity)
    {
        Portrait.SetEntity(entity);
        Portrait.Visible = entity != null;
        UpdateVisualState();
        InvalidateArrange();
    }

    public void AdvanceTimeline(float frameTime)
    {
        var dt = Math.Clamp(frameTime, 0f, MaxAnimationFrameTime);
        _cardElapsed += dt;

        if (!MotionEnabled())
        {
            if (!_revealed && _roleApplied)
                TriggerReveal();

            _timelineTime = 2f;
            _revealElapsed = 1f;
            UpdateVisualState();
            return;
        }

        _timelineTime += dt;
        if (_revealed)
            _revealElapsed += dt;

        UpdateVisualState();
    }

    public void TriggerReveal()
    {
        if (_revealed)
            return;

        _revealed = true;
        _revealElapsed = MotionEnabled() ? 0f : 1f;
        _titleText.Text = _pendingTitle;
        TitleLayer.Visible = !string.IsNullOrEmpty(_pendingTitle);
        AntagFigure.Visible = _antagFigureEntity != null;
        AntagFadeOverlay.Visible = AntagFigure.Visible;
        UpdateVisualState();
        InvalidateArrange();
    }

    public bool BeginExit()
    {
        _exitTransition.Start(ExitDurationSeconds, 1f, 0f);
        return AdvanceExit(0f);
    }

    public bool AdvanceExit(float frameTime)
    {
        if (!CanAnimateExit())
            _exitTransition.Finish();
        else
            _exitTransition.Advance(Math.Max(0f, frameTime));

        _exitAlpha = Math.Clamp(_exitTransition.Opacity, 0f, 1f);
        _backdropAlpha = _exitAlpha;
        ApplyBackdropState();
        UpdateVisualState();
        return _exitTransition.Finished;
    }

    public void DisposeResources()
    {
        Portrait.SetEntity(null);
        ClearColleagues();
        ClearAntagFigure();
        VignetteBackdrop.DisposeShader();
        AntagFadeOverlay.DisposeShader();
        BeamBackdrop.DisposeShader();
    }

    [Obsolete("Use DisposeResources")]
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            DisposeResources();

        base.Dispose(disposing);
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);

        if (args.Function == EngineKeyFunctions.UIClick || args.Function == EngineKeyFunctions.Use)
        {
            RequestSkipOnce();
            args.Handle();
        }
        else if (IsPointerBind(args.Function))
        {
            args.Handle();
        }
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);

        if (IsPointerBind(args.Function))
            args.Handle();
    }

    private void RequestSkipOnce()
    {
        if (_skipOnce)
            return;

        _skipOnce = true;
        SkipRequested?.Invoke();
    }

    private static bool IsPointerBind(BoundKeyFunction function)
    {
        return function == EngineKeyFunctions.UIClick
               || function == EngineKeyFunctions.UIRightClick
               || function == EngineKeyFunctions.Use
               || function == EngineKeyFunctions.UseSecondary;
    }

    private string ResolveTitleText(RoundIntroEvent data, IPrototypeManager prototypes)
    {
        return ResolveTitleText(data, _theme, prototypes);
    }

    internal static string ResolveTitleText(RoundIntroEvent data, RoundIntroRoleVisual theme, IPrototypeManager prototypes)
    {
        if (theme.TitleLocKey is { } locKey)
            return Loc.GetString(locKey).ToUpperInvariant();

        if (data.Antagonist is { } antagId && prototypes.TryIndex(antagId, out var antag))
            return Loc.GetString(antag.Name).ToUpperInvariant();

        if (data.Antagonist is { } rawId)
            return rawId.Id.ToUpperInvariant();

        if (data.TitleLocKey is { Length: > 0 } titleKey)
            return Loc.GetString(titleKey).ToUpperInvariant();

        return Loc.GetString("mini-round-intro-crew").ToUpperInvariant();
    }

    private void SpawnColleagues(RoundIntroColleague[] colleagues, IPrototypeManager prototypes)
    {
        var count = Math.Min(colleagues.Length, 20);
        if (count == 0)
            return;

        var stationSpawning = _entities.System<StationSpawningSystem>();

        // Strictly back-to-front: L10, R10, ..., L1, R1, then HERO on top.
        var maxPair = (count - 1) / 2;
        for (var pair = maxPair; pair >= 0; pair--)
        {
            TryAddColleagueSlot(pair * 2, pair, -1f);
            TryAddColleagueSlot(pair * 2 + 1, pair, 1f);
        }

        Portrait.SetPositionInParent(LineupStage.ChildCount - 1);

        void TryAddColleagueSlot(int index, int pairIndex, float sideSign)
        {
            if (index >= count)
                return;

            var dummy = CreateColleagueDummy(colleagues[index], prototypes, stationSpawning);
            if (dummy == null)
                return;

            var (rawScaleX, rawScaleY, boundsWidth) = GetSpriteMetrics(dummy.Value);
            var view = new SpriteView
            {
                OverrideDirection = Direction.South,
                Stretch = SpriteView.StretchMode.None,
                SpriteOffset = false,
                MouseFilter = MouseFilterMode.Ignore,
            };
            view.SetEntity(dummy);

            LineupStage.AddChild(view);
            _colleagueDummies.Add(dummy.Value);
            _colleagueSlots.Add(new ColleagueSlot
            {
                Sprite = view,
                PairIndex = pairIndex,
                SideSign = sideSign,
                RawScaleX = rawScaleX,
                RawScaleY = rawScaleY,
                BoundsWidth = boundsWidth,
                WaveProgress = MotionEnabled() ? 0f : 1f,
            });
        }
    }

    private EntityUid? CreateColleagueDummy(
        RoundIntroColleague colleague,
        IPrototypeManager prototypes,
        StationSpawningSystem stationSpawning)
    {
        prototypes.TryIndex(colleague.Job, out var job);

        EntityUid dummy;
        HumanoidCharacterProfile? visualProfile = null;
        var specialEntity = job?.JobPreviewEntity ?? (EntProtoId?) job?.JobEntity;
        if (specialEntity is { } protoId && prototypes.HasIndex(protoId))
        {
            dummy = _entities.SpawnEntity(protoId, MapCoordinates.Nullspace);
        }
        else
        {
            var species = prototypes.TryIndex(colleague.Appearance.Species, out var speciesProto)
                ? speciesProto
                : prototypes.Index(SharedHumanoidAppearanceSystem.DefaultSpecies);
            dummy = _entities.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);

            visualProfile = new HumanoidCharacterProfile()
                .WithSpecies(species.ID)
                .WithSex(colleague.Appearance.Sex)
                .WithCharacterAppearance(colleague.Appearance.Appearance);
            _entities.System<HumanoidAppearanceSystem>().LoadProfile(dummy, visualProfile);
        }

        if (job != null && visualProfile != null)
        {
            var roleLoadoutId = LoadoutSystem.GetJobPrototype(job.ID);
            if (prototypes.TryIndex<RoleLoadoutPrototype>(roleLoadoutId, out var roleLoadoutProto))
            {
                var loadout = visualProfile.GetLoadoutOrDefault(roleLoadoutId, null, visualProfile.Species, _entities, prototypes);
                stationSpawning.EquipRoleLoadout(dummy, loadout, roleLoadoutProto);
            }
        }

        if (job?.StartingGear != null)
            stationSpawning.EquipStartingGear(dummy, job.StartingGear, raiseEvent: false);

        return dummy;
    }

    private EntityUid? CreateAntagFigure(
        RoundIntroFigureSpec spec,
        IPrototypeManager prototypes,
        SpriteSystem? sprites)
    {
        if (spec.SpriteRsi is { } rsiPath && spec.SpriteLayers is { Length: > 0 } layers && sprites != null)
        {
            var fig = _entities.SpawnEntity(null, MapCoordinates.Nullspace);
            var spriteComp = _entities.EnsureComponent<SpriteComponent>(fig);
            var hasUnshaded = prototypes.HasIndex<ShaderPrototype>(UnshadedShaderId);
            var resPath = new ResPath(rsiPath);

            foreach (var layerSpec in layers)
            {
                var idx = sprites.AddLayer((fig, spriteComp), new SpriteSpecifier.Rsi(resPath, layerSpec.State));
                if (layerSpec.Color is { } col)
                    spriteComp.LayerSetColor(idx, col);
                if (layerSpec.Unshaded && hasUnshaded)
                    spriteComp.LayerSetShader(idx, UnshadedShaderId);
            }

            return fig;
        }

        var species = prototypes.Index(SharedHumanoidAppearanceSystem.DefaultSpecies);
        var dummy = _entities.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
        var profile = HumanoidCharacterProfile.DefaultWithSpecies(species.ID).WithSex(Sex.Male);
        _entities.System<HumanoidAppearanceSystem>().LoadProfile(dummy, profile);

        var inventory = _entities.System<InventorySystem>();
        TryEquipSlot(inventory, dummy, "jumpsuit", spec.Jumpsuit);
        TryEquipSlot(inventory, dummy, "outerClothing", spec.OuterClothing);
        TryEquipSlot(inventory, dummy, "head", spec.Head);
        TryEquipSlot(inventory, dummy, "mask", spec.Mask);
        TryEquipSlot(inventory, dummy, "eyes", spec.Eyes);
        TryEquipSlot(inventory, dummy, "gloves", spec.Gloves);
        TryEquipSlot(inventory, dummy, "shoes", spec.Shoes);

        if (spec.HeldItem is { } heldProto && prototypes.HasIndex<EntityPrototype>(heldProto))
        {
            var held = _entities.SpawnEntity(heldProto, MapCoordinates.Nullspace);
            if (spec.HeldToggleColor is { } toggleColor)
            {
                if (_entities.TryGetComponent<ItemToggleComponent>(held, out var toggle))
                    toggle.Activated = true;

                var appearance = _entities.System<AppearanceSystem>();
                appearance.SetData(held, ToggleableVisuals.Color, toggleColor);
                appearance.SetData(held, ToggleableVisuals.Enabled, true);
            }

            if (_entities.System<HandsSystem>().TryForcePickupAnyHand(dummy, held, checkActionBlocker: false))
            {
                _entities.System<ItemSystem>().VisualsChanged(held);
                _antagFigureItems.Add(held);
            }
            else if (_entities.EntityExists(held))
            {
                _entities.DeleteEntity(held);
            }
        }

        return dummy;
    }

    private void TryEquipSlot(InventorySystem inventory, EntityUid dummy, string slot, string? protoId)
    {
        if (protoId == null || !_prototypes.HasIndex<EntityPrototype>(protoId))
            return;

        var item = _entities.SpawnEntity(protoId, MapCoordinates.Nullspace);
        if (inventory.TryEquip(dummy, item, slot, silent: true, force: true))
            _antagFigureItems.Add(item);
        else if (_entities.EntityExists(item))
            _entities.DeleteEntity(item);
    }

    private void ClearColleagues()
    {
        foreach (var slot in _colleagueSlots)
        {
            slot.Sprite.SetEntity(null);
            slot.Sprite.Orphan();
        }
        _colleagueSlots.Clear();

        foreach (var dummy in _colleagueDummies)
        {
            if (_entities.EntityExists(dummy))
                _entities.DeleteEntity(dummy);
        }
        _colleagueDummies.Clear();
    }

    private void ClearAntagFigure()
    {
        AntagFigure.SetEntity(null);
        AntagFigure.Visible = false;
        AntagFadeOverlay.Visible = false;

        foreach (var item in _antagFigureItems)
        {
            if (_entities.EntityExists(item))
                _entities.DeleteEntity(item);
        }
        _antagFigureItems.Clear();

        if (_antagFigureEntity is { } figure && _entities.EntityExists(figure))
            _entities.DeleteEntity(figure);
        _antagFigureEntity = null;
    }

    private void ApplyBackdropState()
    {
        var alpha = _exitAlpha < 1f ? _exitAlpha : Math.Clamp(_backdropTransition.Opacity, 0f, 1f);
        _backdropAlpha = alpha;
        VignetteBackdrop.BackdropAlpha = alpha;
        AntagFadeOverlay.BackdropAlpha = alpha;
        BeamBackdrop.BackdropAlpha = alpha;
    }

    private void UpdateVisualState()
    {
        var motion = MotionEnabled();
        var viewportHeight = Height > 1f ? Height : 720f;
        var heroBaseScale = ComputeHeroBaseScale(viewportHeight);
        var titleMaxWidth = Width > 1f ? Width * UIScale * 0.94f : 0f;

        var hintP = motion
            ? EaseOutCubic(Math.Clamp((_cardElapsed - SkipHintDelay) / SkipHintFadeDuration, 0f, 1f))
            : 1f;
        SkipHint.Modulate = Color.White.WithAlpha(hintP * SkipHintTargetAlpha * _exitAlpha);

        if (!_roleApplied)
        {
            var identityFade = _backdropAlpha;
            CharacterName.Modulate = Color.White.WithAlpha(identityFade);
            StationName.Modulate = Color.White.WithAlpha(identityFade);
            BeamBackdrop.BeamExpand = 0f;
            BeamBackdrop.BeamIntensity = 0f;
            BeamBackdrop.ShadowAlpha = 0f;
            return;
        }

        // Suspense & entrance: hero zoom (0.90 -> 1.00) while fully opaque. Fading the sprite in would
        // show bright hair and details before the dark body, so the character appears whole.
        var portraitProgress = motion ? EaseOutCubic(Math.Clamp(_timelineTime / PortraitZoomDuration, 0f, 1f)) : 1f;
        var portraitFactor = 0.90f + 0.10f * portraitProgress;
        var (_, heroScaleY, _) = GetSpriteMetrics(Portrait.Entity?.Owner);
        var heroNorm = Math.Clamp(1f / heroScaleY, 0.78f, 1.30f);
        var heroScale = heroBaseScale * heroNorm * portraitFactor;

        SetSpriteScale(Portrait, new Vector2(heroScale));
        Portrait.Modulate = Color.White.WithAlpha(_exitAlpha);
        BeamBackdrop.ShadowAlpha = portraitProgress * _exitAlpha;

        // Identity text & role row fade-in cleanly without waiting for portrait bounds.
        var nameFade = motion ? EaseOutCubic(Math.Clamp(_timelineTime / 0.25f, 0f, 1f)) : 1f;
        var roleFade = motion ? EaseOutCubic(Math.Clamp((_timelineTime - 0.12f) / 0.28f, 0f, 1f)) : 1f;
        CharacterName.Modulate = Color.White.WithAlpha(nameFade * _exitAlpha);
        StationName.Modulate = Color.White.WithAlpha(nameFade * _exitAlpha);
        RoleName.Modulate = Color.White.WithAlpha(roleFade * _exitAlpha);
        RoleIcon.Modulate = Color.White.WithAlpha(roleFade * _exitAlpha);

        // Colleague outward wave from center.
        var waveChanged = false;
        foreach (var slot in _colleagueSlots)
        {
            var waveP = motion
                ? EaseOutCubic(Math.Clamp((_timelineTime - slot.PairIndex * ColleagueWaveStep) / ColleagueWaveDuration, 0f, 1f))
                : 1f;
            if (MathF.Abs(slot.WaveProgress - waveP) > 0.0005f)
            {
                slot.WaveProgress = waveP;
                waveChanged = true;
            }

            var brightness = 0.40f + 0.48f * MathF.Pow(0.82f, slot.PairIndex);
            slot.Sprite.Modulate = new Color(brightness, brightness, brightness, waveP * _exitAlpha);
        }

        // Impact beat: crisp ribbon sweep + 1.6x -> 1.0x bloom + +/-15% breath + colored CAPS slam + 2x antag figure.
        if (_revealed)
        {
            var beamExpand = motion ? EaseOutQuint(Math.Clamp(_revealElapsed / BeamExpandDuration, 0f, 1f)) : 1f;
            float beamIntensity;
            if (!motion)
            {
                beamIntensity = 1f;
            }
            else if (_revealElapsed < BeamBloomRiseDuration)
            {
                beamIntensity = BeamBloomPeak * EaseOutCubic(_revealElapsed / BeamBloomRiseDuration);
            }
            else if (_revealElapsed < BeamBloomRiseDuration + BeamBloomSettleDuration)
            {
                var settleP = (_revealElapsed - BeamBloomRiseDuration) / BeamBloomSettleDuration;
                beamIntensity = BeamBloomPeak - (BeamBloomPeak - 1f) * EaseOutCubic(settleP);
            }
            else
            {
                var holdElapsed = _revealElapsed - (BeamBloomRiseDuration + BeamBloomSettleDuration);
                beamIntensity = 1f + 0.15f * MathF.Sin(holdElapsed * 2.4f);
            }

            BeamBackdrop.BeamExpand = beamExpand;
            BeamBackdrop.BeamIntensity = beamIntensity;
            BeamBackdrop.ShaderTime = _revealElapsed;

            var titleP = motion ? EaseOutCubic(Math.Clamp(_revealElapsed / TitleRevealDuration, 0f, 1f)) : 1f;
            var titleScale = motion ? 1.24f - 0.24f * titleP : 1f;
            _titleText.SetVisualState(_theme.TitleColor, _theme.GlowColor, titleP * _exitAlpha, titleScale, titleMaxWidth);

            if (AntagFigure.Visible)
            {
                var figP = motion ? EaseOutCubic(Math.Clamp(_revealElapsed / FigureRevealDuration, 0f, 1f)) : 1f;
                var nextScale = motion ? 0.90f + 0.10f * figP : 1f;
                if (MathF.Abs(_figureScale - nextScale) > 0.0005f)
                {
                    _figureScale = nextScale;
                    waveChanged = true;
                }

                var mult = _theme.Figure?.ScaleMultiplier ?? 2.0f;
                SetSpriteScale(AntagFigure, new Vector2(heroBaseScale * mult * _figureScale));
                var tint = Color.InterpolateBetween(Color.White, _theme.BeamCenterColor, 0.35f);
                AntagFigure.Modulate = tint.WithAlpha(figP * TargetFigureAlpha * _exitAlpha);
            }
        }
        else
        {
            BeamBackdrop.BeamExpand = 0f;
            BeamBackdrop.BeamIntensity = 0f;
            BeamBackdrop.ShaderTime = 0f;
            _titleText.SetVisualState(_theme.TitleColor, _theme.GlowColor, 0f, 1f, titleMaxWidth);
        }

        if (waveChanged)
            InvalidateArrange();
    }

    protected override void Resized()
    {
        base.Resized();
        ApplyResponsiveTypography(Width > 1f ? Width : 1280f, Height > 1f ? Height : 720f, force: false);
        UpdateVisualState();
    }

    private void ApplyResponsiveTypography(float viewportWidth, float viewportHeight, bool force)
    {
        var w = MathF.Max(320f, viewportWidth);
        var h = MathF.Max(240f, viewportHeight);

        var titlePx = Math.Clamp((int) MathF.Round(MathF.Min(h * 0.105f, w * 0.068f)), 36, 114);
        var namePx = Math.Clamp((int) MathF.Round(h * 0.039f), 22, 42);
        var rolePx = Math.Clamp((int) MathF.Round(h * 0.027f), 15, 28);
        var stationPx = Math.Clamp((int) MathF.Round(h * 0.022f), 13, 22);
        var skipPx = Math.Clamp((int) MathF.Round(h * 0.019f), 12, 18);

        if (_boldFont != null)
        {
            if (force || _cachedTitleFontSize != titlePx)
            {
                _cachedTitleFontSize = titlePx;
                _titleText.SetFont(new VectorFont(_boldFont, titlePx));
            }

            if (force || _cachedNameFontSize != namePx)
            {
                _cachedNameFontSize = namePx;
                CharacterName.FontOverride = new VectorFont(_boldFont, namePx);
            }

            if (force || _cachedRoleFontSize != rolePx)
            {
                _cachedRoleFontSize = rolePx;
                RoleName.FontOverride = new VectorFont(_boldFont, rolePx);
            }
        }

        if (_regularFont != null)
        {
            if (force || _cachedStationFontSize != stationPx)
            {
                _cachedStationFontSize = stationPx;
                StationName.FontOverride = new VectorFont(_regularFont, stationPx);
            }

            if (force || _cachedSkipFontSize != skipPx)
            {
                _cachedSkipFontSize = skipPx;
                SkipHint.FontOverride = new VectorFont(_regularFont, skipPx);
            }
        }
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var w = MathF.Max(1f, finalSize.X);
        var h = MathF.Max(1f, finalSize.Y);
        ApplyResponsiveTypography(w, h, force: false);

        var heroBaseScale = ComputeHeroBaseScale(h);
        var ribbonTop = h * 0.455f;
        var ribbonBottom = h * 0.690f;
        var ribbonCenterY = (ribbonTop + ribbonBottom) * 0.5f;
        var ribbonHalfHeight = (ribbonBottom - ribbonTop) * 0.5f;
        var heroFeetY = h * 0.702f;

        VignetteBackdrop.BeamCenterY = ribbonCenterY / h;
        BeamBackdrop.BeamCenterY = ribbonCenterY / h;
        BeamBackdrop.BeamHalfHeight = ribbonHalfHeight / h;
        BeamBackdrop.ShadowCenterY = 0.704f;

        VignetteBackdrop.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));

        if (AntagFigure.Visible)
        {
            var mult = _theme.Figure?.ScaleMultiplier ?? 2.0f;
            var figScale = heroBaseScale * mult * _figureScale;
            SetSpriteScale(AntagFigure, new Vector2(figScale));
            var figBox = MathF.Max(220f, figScale * 48f);
            AntagFigure.Arrange(UIBox2.FromDimensions(
                new Vector2(w * 0.5f - figBox * 0.5f, h * 0.49f - figBox * 0.5f),
                new Vector2(figBox, figBox)));
        }

        AntagFadeOverlay.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        BeamBackdrop.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));

        LineupStage.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        var heroHeadTopY = ArrangeLineupChildren(w, h, heroFeetY, heroBaseScale);

        if (TitleLayer.Visible)
        {
            _titleText.Measure(finalSize);
            var titleSize = _titleText.DesiredSize;
            var maxTitleY = MathF.Max(18f, heroHeadTopY - titleSize.Y - 18f);
            var idealTitleY = ribbonTop * 0.42f - titleSize.Y * 0.5f;
            var titleY = Math.Clamp(idealTitleY, 18f, maxTitleY);
            TitleLayer.Arrange(UIBox2.FromDimensions(new Vector2((w - titleSize.X) * 0.5f, titleY), titleSize));
            _titleText.Arrange(UIBox2.FromDimensions(Vector2.Zero, titleSize));
        }

        if (IdentityStack.Visible)
        {
            var idWidth = Math.Clamp(w - 48f, 0f, 760f);
            IdentityStack.MaxWidth = idWidth;
            IdentityStack.Measure(new Vector2(idWidth, h));
            var idSize = IdentityStack.DesiredSize;
            var idY = Math.Clamp(heroFeetY + h * 0.032f, 0f, MathF.Max(0f, h - idSize.Y - 36f));
            IdentityStack.Arrange(UIBox2.FromDimensions(new Vector2((w - idWidth) * 0.5f, idY), new Vector2(idWidth, idSize.Y)));
        }

        SkipHint.Arrange(UIBox2.FromDimensions(Vector2.Zero, finalSize));
        return finalSize;
    }

    private float ArrangeLineupChildren(float width, float height, float heroFeetY, float heroBaseScale)
    {
        var innerX = heroBaseScale * 23.0f;
        var edgeMargin = MathF.Max(30f, width * 0.04f);
        var maxAllowed = MathF.Max(innerX, width * 0.5f - edgeMargin);

        Array.Clear(_pairWideBoost);
        var maxPairUsed = -1;
        foreach (var slot in _colleagueSlots)
        {
            if (slot.PairIndex > maxPairUsed)
                maxPairUsed = slot.PairIndex;
            if (slot.PairIndex < 10 && slot.BoundsWidth > 1.25f)
                _pairWideBoost[slot.PairIndex] = MathF.Max(_pairWideBoost[slot.PairIndex], 0.15f);
        }

        _rawOffsets[0] = innerX;
        for (var p = 1; p < 10; p++)
        {
            var stride = heroBaseScale * (21.5f * MathF.Pow(0.89f, p - 1)) * (1f + _pairWideBoost[p]);
            _rawOffsets[p] = _rawOffsets[p - 1] + stride;
        }

        var stepY = height * 0.0042f;
        foreach (var slot in _colleagueSlots)
        {
            var pair = slot.PairIndex;
            var slotScale = ColleagueSlotScale(heroBaseScale, pair);
            var norm = Math.Clamp(1f / slot.RawScaleY, 0.68f, 1.28f);
            if (slot.BoundsWidth > 1.25f)
                norm = MathF.Max(0.58f, MathF.Min(norm, 1.25f / slot.BoundsWidth));

            var maxAllowedViewScale = heroBaseScale * 0.84f / slot.RawScaleY;
            var colViewScale = MathF.Min(slotScale * norm, maxAllowedViewScale);
            SetSpriteScale(slot.Sprite, new Vector2(colViewScale));

            var targetX = width * 0.5f + slot.SideSign * ResolvePairOffset(pair, maxPairUsed, innerX, maxAllowed);
            var centerX = targetX - slot.SideSign * (20f * (1f - slot.WaveProgress));
            var feetY = heroFeetY - pair * stepY;
            var centerY = feetY - 15f * colViewScale * slot.RawScaleY;
            var boxSize = MathF.Max(140f, colViewScale * slot.RawScaleY * 38f);

            slot.Sprite.Arrange(UIBox2.FromDimensions(
                new Vector2(centerX - boxSize * 0.5f, centerY - boxSize * 0.5f),
                new Vector2(boxSize, boxSize)));
        }

        var (_, heroScaleY, _) = GetSpriteMetrics(Portrait.Entity?.Owner);
        var heroNorm = Math.Clamp(1f / heroScaleY, 0.78f, 1.30f);
        var heroViewScale = heroBaseScale * heroNorm;
        var heroCenterY = heroFeetY - 15f * heroViewScale * heroScaleY;
        var portraitBox = MathF.Max(184f, heroViewScale * heroScaleY * 38f);

        Portrait.Arrange(UIBox2.FromDimensions(
            new Vector2(width * 0.5f - portraitBox * 0.5f, heroCenterY - portraitBox * 0.5f),
            new Vector2(portraitBox, portraitBox)));

        return heroFeetY - 30f * heroViewScale * heroScaleY;
    }

    private float ResolvePairOffset(int pair, int maxPairUsed, float innerX, float maxAllowed)
    {
        if (maxPairUsed <= 0)
            return innerX;

        var maxNatural = _rawOffsets[maxPairUsed];
        if (maxPairUsed >= 5 && maxNatural > innerX + 1f)
        {
            var fraction = (_rawOffsets[pair] - innerX) / (maxNatural - innerX);
            return innerX + fraction * (maxAllowed - innerX);
        }

        if (maxNatural > maxAllowed && maxNatural > innerX + 1f)
        {
            var fraction = (_rawOffsets[pair] - innerX) / (maxNatural - innerX);
            return innerX + fraction * (maxAllowed - innerX);
        }

        return _rawOffsets[pair];
    }

    private (float ScaleX, float ScaleY, float BoundsWidth) GetSpriteMetrics(EntityUid? entity)
    {
        if (entity is not { } uid || !_entities.TryGetComponent<SpriteComponent>(uid, out var sprite))
            return (1f, 1f, 1f);

        var sx = MathF.Max(0.25f, MathF.Abs(sprite.Scale.X));
        var sy = MathF.Max(0.25f, MathF.Abs(sprite.Scale.Y));
        var bw = MathF.Max(0.5f, sprite.Bounds.Width * sx);
        return (sx, sy, bw);
    }

    private static float ComputeHeroBaseScale(float viewportHeight)
    {
        return Math.Clamp(viewportHeight * 0.355f / 32f, 3.6f, 14.0f);
    }

    // SpriteView.Scale has no change check and invalidates measure on every set. Re-assigning the same
    // value each frame kept the whole card (22 sprite views, labels, title) re-measuring and re-arranging
    // forever, so only touch it when the value actually moves.
    private static void SetSpriteScale(SpriteView view, Vector2 scale)
    {
        var current = view.Scale;
        if (MathF.Abs(current.X - scale.X) < 0.0005f && MathF.Abs(current.Y - scale.Y) < 0.0005f)
            return;

        view.Scale = scale;
    }

    private static float ColleagueSlotScale(float heroBaseScale, int pairIndex)
    {
        return heroBaseScale * (0.44f + 0.40f * MathF.Pow(0.84f, pairIndex));
    }

    private static float EaseOutCubic(float t)
    {
        var inv = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv;
    }

    private static float EaseOutQuint(float t)
    {
        var inv = 1f - Math.Clamp(t, 0f, 1f);
        return 1f - inv * inv * inv * inv * inv;
    }
}
