// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-tgstation-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Shared._Mini.DonorPets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Mini.DonorPets;

/// <summary>
/// Lobby window for picking a donor pet. Same dark purple language as the ghost shop.
/// </summary>
public sealed class DonorPetWindow : DefaultWindow
{
    private static readonly Color WindowBackgroundColor = Color.FromHex("#0e0c14");
    private static readonly Color HeroPanelColor = Color.FromHex("#1a1622").WithAlpha(0.95f);
    private static readonly Color AccentColor = Color.FromHex("#8c7da8");
    private static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    private static readonly Color CardBackgroundColor = Color.FromHex("#1e1a26").WithAlpha(0.9f);
    private static readonly Color CardHoverColor = Color.FromHex("#262133").WithAlpha(0.95f);
    private static readonly Color SelectedCardColor = Color.FromHex("#1e4d3a").WithAlpha(0.75f);
    private static readonly Color SelectedBorderColor = Color.FromHex("#3fb950").WithAlpha(0.85f);
    private static readonly Color LockedColor = Color.FromHex("#c95151");

    private const float CardWidth = 220f;
    private const float CardHeight = 260f;
    private const float CardImageSize = 140f;
    private const float PreviewImageSize = 200f;
    private const float PreviewPanelWidth = 290f;

    private readonly DonorPetUiSystem _system;
    private readonly IPrototypeManager _prototypes;

    private Label _levelLabel = null!;
    private Label _selectedLabel = null!;
    private Label _statusLabel = null!;
    private AnimatedPetView _previewView = null!;
    private Label _previewName = null!;
    private RichTextLabel _previewDesc = null!;
    private Button _previewButton = null!;
    private DonateLockButton _previewLockButton = null!;
    private Button _removeButton = null!;
    private BoxContainer _cardsRow = null!;
    private Label _emptyLabel = null!;
    private ScrollContainer _scroll = null!;

    private DonorPetState? _state;
    private string? _previewPetId;
    private readonly List<PetCard> _cards = new();
    private PetCard? _hoveredCard;

    public DonorPetWindow(DonorPetUiSystem system, IPrototypeManager prototypes)
    {
        _system = system;
        _prototypes = prototypes;

        Title = Loc.GetString("donor-pet-window-title");
        MinSize = new Vector2(1000, 560);
        SetSize = new Vector2(1000, 580);

        var root = new HoverRoot
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(16, 10),
        };
        root.OnFrame = UpdateHover;

        var backdrop = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat { BackgroundColor = WindowBackgroundColor },
        };
        Contents.AddChild(backdrop);
        backdrop.AddChild(root);

        root.AddChild(BuildHero());

        _statusLabel = new Label
        {
            Visible = false,
            Margin = new Thickness(4, 0, 0, 0),
            Modulate = Color.FromHex("#f0883e"),
        };
        root.AddChild(_statusLabel);

        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 14,
            VerticalExpand = true,
        };
        root.AddChild(body);

        body.AddChild(BuildPreview());
        body.AddChild(BuildCards());
    }

    protected override DragMode GetDragModeFor(Vector2 relativeMousePos)
    {
        var mode = base.GetDragModeFor(relativeMousePos);
        if (mode == DragMode.Move)
            return DragMode.Move;

        return mode & ~(DragMode.Left | DragMode.Right);
    }

    private Control BuildHero()
    {
        var panel = new PanelContainer
        {
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = HeroPanelColor,
                BorderColor = AccentColor.WithAlpha(0.25f),
                BorderThickness = new Thickness(0, 0, 0, 1),
                ContentMarginLeftOverride = 20,
                ContentMarginTopOverride = 12,
                ContentMarginRightOverride = 20,
                ContentMarginBottomOverride = 12,
            },
        };

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };
        panel.AddChild(content);

        var titleRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 16,
        };
        content.AddChild(titleRow);

        titleRow.AddChild(new Label
        {
            Text = Loc.GetString("donor-pet-window-title"),
            StyleClasses = { "LabelBig" },
            Modulate = Color.White,
            HorizontalExpand = true,
        });

        _levelLabel = new Label
        {
            Modulate = AccentColor,
            VerticalAlignment = VAlignment.Center,
        };
        titleRow.AddChild(_levelLabel);

        content.AddChild(new Label
        {
            Text = Loc.GetString("donor-pet-window-subtitle"),
            Modulate = SubtitleColor,
        });

        var selectedRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 10,
            Margin = new Thickness(0, 4, 0, 0),
        };
        content.AddChild(selectedRow);

        _selectedLabel = new Label
        {
            Text = Loc.GetString("donor-pet-window-none-selected"),
            HorizontalExpand = true,
            Modulate = Color.White,
            VerticalAlignment = VAlignment.Center,
        };
        selectedRow.AddChild(_selectedLabel);

        _removeButton = new Button
        {
            Text = Loc.GetString("donor-pet-window-remove"),
            MinSize = new Vector2(160, 28),
        };
        _removeButton.OnPressed += _ => _system.SelectPet(string.Empty);
        selectedRow.AddChild(_removeButton);

        return panel;
    }

    private Control BuildPreview()
    {
        var panel = new PanelContainer
        {
            MinSize = new Vector2(PreviewPanelWidth, 0),
            MaxSize = new Vector2(PreviewPanelWidth, float.PositiveInfinity),
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = CardBackgroundColor,
                BorderColor = AccentColor.WithAlpha(0.3f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 16,
                ContentMarginTopOverride = 16,
                ContentMarginRightOverride = 16,
                ContentMarginBottomOverride = 16,
            },
        };

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 8,
        };
        panel.AddChild(content);

        _previewView = new AnimatedPetView
        {
            MinSize = new Vector2(PreviewImageSize, PreviewImageSize),
            MaxSize = new Vector2(PreviewImageSize, PreviewImageSize),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        content.AddChild(_previewView);

        _previewName = new Label
        {
            StyleClasses = { "FontBold" },
            HorizontalAlignment = HAlignment.Stretch,
            Align = Label.AlignMode.Center,
            Modulate = Color.White,
            ClipText = true,
        };
        content.AddChild(_previewName);

        _previewDesc = new RichTextLabel
        {
            HorizontalAlignment = HAlignment.Center,
            Modulate = SubtitleColor,
            VerticalExpand = true,
        };
        content.AddChild(_previewDesc);

        _previewButton = CreateActionButton(Loc.GetString("donor-pet-select"), new Vector2(240, 34));
        _previewButton.HorizontalAlignment = HAlignment.Center;
        _previewButton.OnPressed += OnPreviewPressed;
        content.AddChild(_previewButton);

        _previewLockButton = new DonateLockButton(new Vector2(240, 34))
        {
            Visible = false,
            HorizontalAlignment = HAlignment.Center,
        };
        content.AddChild(_previewLockButton);

        return panel;
    }

    private Control BuildCards()
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalAlignment = VAlignment.Top,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#121018").WithAlpha(0.55f),
                BorderColor = AccentColor.WithAlpha(0.15f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 12,
                ContentMarginTopOverride = 12,
                ContentMarginRightOverride = 8,
                ContentMarginBottomOverride = 12,
            },
        };

        _scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            ReturnMeasure = true,
            HScrollEnabled = true,
            VScrollEnabled = false,
        };
        panel.AddChild(_scroll);

        var scrollContent = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        _scroll.AddChild(scrollContent);

        _cardsRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 10,
            VerticalAlignment = VAlignment.Top,
        };
        scrollContent.AddChild(_cardsRow);

        _emptyLabel = new Label
        {
            Visible = false,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Modulate = SubtitleColor,
        };
        scrollContent.AddChild(_emptyLabel);

        return panel;
    }

    private static Button CreateActionButton(string text, Vector2 size)
    {
        var button = new Button
        {
            MinSize = size,
            MaxSize = size,
            Text = text,
        };
        button.Label.StyleClasses.Add("LabelHeading");
        button.Label.Modulate = Color.White;
        return button;
    }

    public void UpdateState(DonorPetState state)
    {
        _state = state;

        _levelLabel.Visible = state.DonorLevel > 0;
        _levelLabel.Text = state.DonorLevel > 0
            ? Loc.GetString("donor-pet-window-level", ("tier", GetTierName(state.DonorLevel)))
            : string.Empty;

        _statusLabel.Visible = !string.IsNullOrEmpty(state.Error);
        _statusLabel.Text = state.Error ?? string.Empty;

        var selectedId = state.SelectedPetId;
        var selectedProto = selectedId != null && _prototypes.TryIndex<DonorPetPrototype>(selectedId, out var proto)
            ? proto
            : null;

        _selectedLabel.Text = selectedProto != null
            ? Loc.GetString("donor-pet-window-selected", ("name", Loc.GetString(selectedProto.Name)))
            : Loc.GetString("donor-pet-window-none-selected");
        _removeButton.Visible = selectedProto != null;

        _cards.Clear();
        _hoveredCard = null;
        _cardsRow.RemoveAllChildren();
        foreach (var entry in state.Pets)
        {
            if (_prototypes.TryIndex<DonorPetPrototype>(entry.Id, out var petProto))
                _cardsRow.AddChild(CreateCard(petProto, entry));
        }

        _emptyLabel.Visible = state.Pets.Count == 0;
        _emptyLabel.Text = Loc.GetString("donor-pet-window-empty");

        var selectedPreview = state.SelectedPetId
                              ?? state.Pets.FirstOrDefault(p => p.Unlocked)?.Id
                              ?? state.Pets.FirstOrDefault()?.Id;

        ShowPreview(selectedPreview);
    }

    /// <summary>
    /// Tracks the card under the cursor: the hovered card reveals its required support tier.
    /// The side preview always stays on the selected pet.
    /// </summary>
    private void UpdateHover()
    {
        if (_state == null || _cards.Count == 0)
            return;

        var mouse = UserInterfaceManager.MousePositionScaled.Position;
        PetCard? hovered = null;
        if (_scroll.GlobalRect.Contains(mouse))
        {
            foreach (var card in _cards)
            {
                if (card.Card.GlobalRect.Contains(mouse))
                {
                    hovered = card;
                    break;
                }
            }
        }

        if (ReferenceEquals(hovered, _hoveredCard))
            return;

        SetCardHover(_hoveredCard, false);
        _hoveredCard = hovered;
        SetCardHover(_hoveredCard, true);
    }

    private void SetCardHover(PetCard? card, bool hover)
    {
        if (card == null)
            return;

        card.Card.PanelOverride = MakeCardStyle(card.Selected, hover);
        card.Requirement.Modulate = (card.Unlocked ? AccentColor : LockedColor).WithAlpha(hover ? 1f : 0f);
    }

    private Control CreateCard(DonorPetPrototype proto, DonorPetEntry entry)
    {
        var selected = entry.Selected;

        var card = new PanelContainer
        {
            MinSize = new Vector2(CardWidth, CardHeight),
            MaxSize = new Vector2(CardWidth, CardHeight),
            VerticalAlignment = VAlignment.Top,
        };
        card.PanelOverride = MakeCardStyle(selected, false);

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        card.AddChild(content);

        var view = new AnimatedPetView
        {
            MinSize = new Vector2(CardImageSize, CardImageSize),
            MaxSize = new Vector2(CardImageSize, CardImageSize),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            Modulate = entry.Unlocked ? Color.White : Color.White.WithAlpha(0.35f),
        };
        view.SetAnimatedPrototype(proto.Pet);
        content.AddChild(view);

        content.AddChild(new Label
        {
            Text = Loc.GetString(proto.Name),
            StyleClasses = { "FontBold" },
            HorizontalAlignment = HAlignment.Stretch,
            Align = Label.AlignMode.Center,
            Modulate = entry.Unlocked ? Color.White : Color.White.WithAlpha(0.6f),
            ClipText = true,
            MaxWidth = CardWidth - 16,
        });

        // Only the hovered card shows which support tier it needs; the rest of the time cards stay clean.
        var requirement = new Label
        {
            Text = Loc.GetString("donor-pet-requires", ("tier", GetTierName(proto.Tier))),
            StyleClasses = { "LabelSmall" },
            HorizontalAlignment = HAlignment.Stretch,
            Align = Label.AlignMode.Center,
            Modulate = (entry.Unlocked ? AccentColor : LockedColor).WithAlpha(0f),
            ClipText = true,
            MaxWidth = CardWidth - 16,
        };
        content.AddChild(requirement);

        // Прижимает кнопку к низу карточки, чтобы карточки призраков и питомцев были одной высоты и стиля.
        content.AddChild(new Control { VerticalExpand = true });

        if (!entry.Unlocked)
        {
            content.AddChild(new DonateLockButton(new Vector2(176, 30))
            {
                HorizontalAlignment = HAlignment.Center,
            });
        }
        else
        {
            var button = CreateActionButton(
                entry.Selected ? Loc.GetString("donor-pet-selected") : Loc.GetString("donor-pet-select"),
                new Vector2(176, 30));
            button.HorizontalAlignment = HAlignment.Center;

            if (entry.Selected)
            {
                button.Disabled = true;
            }
            else
            {
                button.OnPressed += _ => _system.SelectPet(proto.ID);
            }

            content.AddChild(button);
        }

        _cards.Add(new PetCard
        {
            Card = card,
            Requirement = requirement,
            Proto = proto,
            Unlocked = entry.Unlocked,
            Selected = selected,
        });

        return card;
    }

    private static StyleBoxFlat MakeCardStyle(bool selected, bool hover)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = selected ? SelectedCardColor : hover ? CardHoverColor : CardBackgroundColor,
            BorderColor = selected ? SelectedBorderColor : Color.Transparent,
            BorderThickness = new Thickness(2),
            ContentMarginLeftOverride = 8,
            ContentMarginTopOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginBottomOverride = 8,
        };
    }

    private void OnPreviewPressed(BaseButton.ButtonEventArgs args)
    {
        if (_previewPetId == null || _state == null)
            return;

        var entry = _state.Pets.FirstOrDefault(p => p.Id == _previewPetId);
        if (entry is { Unlocked: true, Selected: false })
            _system.SelectPet(_previewPetId);
    }

    private void ShowPreview(string? petId)
    {
        if (petId == null || _state == null || !_prototypes.TryIndex<DonorPetPrototype>(petId, out var proto))
        {
            _previewPetId = null;
            _previewView.SetAnimatedPrototype(null);
            _previewName.Text = Loc.GetString("donor-pet-window-none-selected");
            _previewDesc.SetMessage(Loc.GetString("donor-pet-window-preview-hint"), SubtitleColor);
            _previewButton.Visible = true;
            _previewLockButton.Visible = false;
            _previewButton.Disabled = true;
            _previewButton.Text = Loc.GetString("donor-pet-select");
            return;
        }

        _previewPetId = petId;
        _previewView.SetAnimatedPrototype(proto.Pet);
        _previewName.Text = Loc.GetString(proto.Name);
        _previewDesc.SetMessage(Loc.GetString(proto.Description), SubtitleColor);

        var entry = _state.Pets.FirstOrDefault(p => p.Id == petId);
        var unlocked = entry?.Unlocked == true;
        var selected = entry?.Selected == true;

        _previewLockButton.Visible = !unlocked;
        _previewButton.Visible = unlocked;
        _previewButton.Disabled = selected;
        _previewButton.Text = selected
            ? Loc.GetString("donor-pet-selected")
            : Loc.GetString("donor-pet-select");
    }

    private static string GetTierName(int tier)
    {
        var clamped = Math.Clamp(tier, 1, 5);
        return Loc.GetString($"donor-pet-tier-{clamped}");
    }

    private sealed class PetCard
    {
        public PanelContainer Card = null!;
        public Label Requirement = null!;
        public DonorPetPrototype Proto = null!;
        public bool Unlocked;
        public bool Selected;
    }

    /// <summary>
    /// The window itself is not in the control tree when embedded as a shop tab, so the visible root
    /// owns the per-frame hover check.
    /// </summary>
    private sealed class HoverRoot : BoxContainer
    {
        public Action? OnFrame;

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            OnFrame?.Invoke();
        }
    }
}
