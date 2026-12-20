// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Lobby.UI;
using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Shared.Guidebook;
using Content.Shared.Preferences;
using Content.Shared._Mini.MiniCCVars;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client.Lobby.UI.Roles;

/// <summary>
/// Compact job row with a pixel-style priority slider.
/// </summary>
public sealed class JobPrioritySelector : BoxContainer
{
    // Job RSI icons are 8x8; scale 3.75 → 30px on screen.
    private const float JobIconScale = 3f;
    private const int JobIconBoxSize = 30;
    private const int JobRowHeight = 38;
    private const float WhitelistPopupGap = 4f;
    private const float WhitelistPopupHitMargin = 8f;
    private const float WhitelistPopupTextMaxWidth = 280f;

    private readonly Label _title;
    private readonly PixelJobPrioritySlider _prioritySlider;
    private readonly RoleLockIcon _lockIcon;
    private readonly TextureButton _help;
    private readonly Button _loadoutButton;
    private readonly IUserInterfaceManager _uiManager;
    private readonly IConfigurationManager _cfg;
    private readonly IUriOpener _uriOpener;

    private PanelContainer? _whitelistPopup;
    private RichTextLabel? _whitelistPopupText;
    private FormattedMessage? _whitelistRequirements;
    private List<ProtoId<GuideEntryPrototype>>? _guides;
    private Action? _onLoadout;
    private bool _whitelistLocked;

    public event Action<int>? OnSelected;
    public event Action<List<ProtoId<GuideEntryPrototype>>>? OnOpenGuidebook;

    public int Selected => _prioritySlider.Selected;

    public JobPrioritySelector()
    {
        IoCManager.InjectDependencies(this);
        _uiManager = IoCManager.Resolve<IUserInterfaceManager>();
        _cfg = IoCManager.Resolve<IConfigurationManager>();
        _uriOpener = IoCManager.Resolve<IUriOpener>();

        Orientation = LayoutOrientation.Horizontal;
        HorizontalExpand = true;
        MinSize = new Vector2(0, JobRowHeight);
        Margin = new Thickness(0, 0, 0, 0);
        SeparationOverride = 6;

        _title = new Label
        {
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 10, 0),
            MouseFilter = MouseFilterMode.Stop,
            StyleClasses = { StyleNano.StyleClassLabelBig },
            FontColorOverride = LobbyUiStyles.HeaderText,
        };

        _prioritySlider = new PixelJobPrioritySlider
        {
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        _prioritySlider.OnPriorityChanged += priority => OnSelected?.Invoke(priority);

        _lockIcon = new RoleLockIcon
        {
            Visible = false,
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        _lockIcon.OnMouseEntered += _ => ShowWhitelistPopup();

        _help = new TextureButton
        {
            StyleClasses = { "HelpButton" },
        };
        _help.OnPressed += _ =>
        {
            if (_guides != null)
                OnOpenGuidebook?.Invoke(_guides);
        };

        var helpWrapper = new Control
        {
            MinSize = new Vector2(21, 21),
            MaxSize = new Vector2(21, 21),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
            Children = { _help },
        };

        _loadoutButton = new Button
        {
            Text = Loc.GetString("loadout-window"),
            VerticalAlignment = VAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
        };
        _loadoutButton.OnPressed += _ => _onLoadout?.Invoke();

        AddChild(_title);
        AddChild(_prioritySlider);
        AddChild(_lockIcon);
        AddChild(helpWrapper);
        AddChild(_loadoutButton);

        OnVisibilityChanged += _ =>
        {
            if (!VisibleInTree)
                HideWhitelistPopup();
        };
    }

    public void Setup(
        string title,
        string? description,
        TextureRect? icon = null,
        List<ProtoId<GuideEntryPrototype>>? guides = null,
        Action? onLoadout = null,
        bool loadoutAvailable = true)
    {
        _title.Text = title;
        _title.ToolTip = description;
        _guides = guides;
        _help.Visible = guides != null;

        _onLoadout = onLoadout;
        _loadoutButton.Disabled = !loadoutAvailable;
        _loadoutButton.Visible = loadoutAvailable;

        if (icon != null)
        {
            icon.TextureScale = new Vector2(JobIconScale, JobIconScale);
            icon.Stretch = TextureRect.StretchMode.KeepCentered;
            icon.CanShrink = false;
            icon.MinSize = new Vector2(JobIconBoxSize, JobIconBoxSize);
            icon.VerticalAlignment = VAlignment.Center;
            icon.Margin = new Thickness(0, 0, 8, 0);
            AddChild(icon);
            icon.SetPositionFirst();
        }
    }

    public void LockRequirements(FormattedMessage requirements, bool whitelistLocked = false)
    {
        _whitelistLocked = whitelistLocked;
        _whitelistRequirements = whitelistLocked ? requirements : null;
        HideWhitelistPopup();
        _lockIcon.SetRequirements(requirements, !whitelistLocked);
        _lockIcon.Visible = true;
        _prioritySlider.Visible = false;
    }

    public void UnlockRequirements()
    {
        _whitelistLocked = false;
        _whitelistRequirements = null;
        HideWhitelistPopup();
        _lockIcon.Visible = false;
        _prioritySlider.Visible = true;
    }

    // Whitelist popup: shown on hover over the padlock, stays open while the cursor is over the padlock or the popup.
    private void ShowWhitelistPopup()
    {
        if (!_whitelistLocked || _whitelistRequirements is not { } requirements)
            return;

        EnsureWhitelistPopup();
        _whitelistPopupText!.SetMessage(requirements);
        _whitelistPopup!.Visible = true;
        _whitelistPopup.Measure(Vector2Helpers.Infinity);
        PositionWhitelistPopup();
    }

    private void HideWhitelistPopup()
    {
        if (_whitelistPopup != null)
            _whitelistPopup.Visible = false;
    }

    private void EnsureWhitelistPopup()
    {
        if (_whitelistPopup != null)
            return;

        _whitelistPopupText = new RichTextLabel
        {
            MaxWidth = WhitelistPopupTextMaxWidth,
        };

        var whitelistButton = new Button
        {
            Text = Loc.GetString("role-whitelist-get-button"),
            HorizontalAlignment = HAlignment.Right,
        };
        whitelistButton.OnPressed += _ =>
        {
            var url = _cfg.GetCVar(MiniCCVars.InfoLinksWhitelistTest);
            if (!string.IsNullOrWhiteSpace(url))
                _uriOpener.OpenUri(url);

            HideWhitelistPopup();
        };

        var content = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
            Margin = new Thickness(4),
        };
        content.AddChild(_whitelistPopupText);
        content.AddChild(whitelistButton);

        _whitelistPopup = new PanelContainer
        {
            MouseFilter = MouseFilterMode.Stop,
            Visible = false,
        };
        _whitelistPopup.SetOnlyStyleClass(StyleNano.StyleClassTooltipPanel);
        _whitelistPopup.AddChild(content);
        _uiManager.PopupRoot.AddChild(_whitelistPopup);
    }

    private void PositionWhitelistPopup()
    {
        if (_whitelistPopup is not { Visible: true } popup)
            return;

        var size = popup.DesiredSize;
        var rootSize = _uiManager.PopupRoot.Size;
        var anchor = _lockIcon.GlobalRect;

        // Open the popup below the padlock, right-aligned to it; flip above when there is no room below.
        var x = Math.Clamp(anchor.Right - size.X, 0f, MathF.Max(0f, rootSize.X - size.X));
        var y = anchor.Bottom + WhitelistPopupGap;
        if (y + size.Y > rootSize.Y)
            y = MathF.Max(0f, anchor.Top - size.Y - WhitelistPopupGap);

        LayoutContainer.SetPosition(popup, new Vector2(x, y));
    }

    private bool IsMouseOver(Control control)
    {
        var rect = control.GlobalRect;
        var mouse = _uiManager.MousePositionScaled.Position;
        return new UIBox2(
            rect.TopLeft - new Vector2(WhitelistPopupHitMargin),
            rect.BottomRight + new Vector2(WhitelistPopupHitMargin)).Contains(mouse);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        if (_whitelistPopup is not { Visible: true } popup)
            return;

        if (!IsMouseOver(_lockIcon) && !IsMouseOver(popup))
        {
            HideWhitelistPopup();
            return;
        }

        PositionWhitelistPopup();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();

        HideWhitelistPopup();
        _whitelistPopup?.Orphan();
        _whitelistPopup = null;
        _whitelistPopupText = null;
    }

    public void Select(int id) => _prioritySlider.Select(id);
}
