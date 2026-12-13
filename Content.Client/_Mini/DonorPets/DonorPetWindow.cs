// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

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

    private readonly DonorPetUiSystem _system;
    private readonly IPrototypeManager _prototypes;

    private Label _levelLabel = null!;
    private Label _selectedLabel = null!;
    private Label _statusLabel = null!;
    private EntityPrototypeView _previewView = null!;
    private Label _previewName = null!;
    private RichTextLabel _previewDesc = null!;
    private Label _previewTier = null!;
    private Button _previewButton = null!;
    private DonateLockButton _previewLockButton = null!;
    private Button _removeButton = null!;
    private GridContainer _grid = null!;
    private Label _emptyLabel = null!;

    private DonorPetState? _state;
    private string? _previewPetId;

    public DonorPetWindow(DonorPetUiSystem system, IPrototypeManager prototypes)
    {
        _system = system;
        _prototypes = prototypes;

        Title = Loc.GetString("donor-pet-window-title");
        MinSize = new Vector2(1000, 650);
        SetSize = new Vector2(1000, 700);

        var root = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(16, 12),
        };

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
        body.AddChild(BuildGrid());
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
                ContentMarginTopOverride = 18,
                ContentMarginRightOverride = 20,
                ContentMarginBottomOverride = 18,
            },
        };

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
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
            Margin = new Thickness(0, 8, 0, 0),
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
            MinSize = new Vector2(170, 32),
        };
        _removeButton.OnPressed += _ => _system.SelectPet(string.Empty);
        selectedRow.AddChild(_removeButton);

        return panel;
    }

    private Control BuildPreview()
    {
        var panel = new PanelContainer
        {
            MinSize = new Vector2(300, 0),
            MaxSize = new Vector2(300, float.PositiveInfinity),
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

        _previewView = new EntityPrototypeView
        {
            MinSize = new Vector2(0, 220),
            SetSize = new Vector2(260, 220),
            Stretch = SpriteView.StretchMode.Fit,
            HorizontalAlignment = HAlignment.Center,
        };
        content.AddChild(_previewView);

        _previewName = new Label
        {
            StyleClasses = { "LabelHeading" },
            HorizontalAlignment = HAlignment.Center,
            Modulate = Color.White,
        };
        content.AddChild(_previewName);

        _previewDesc = new RichTextLabel
        {
            HorizontalAlignment = HAlignment.Center,
            Modulate = SubtitleColor,
            VerticalExpand = true,
        };
        content.AddChild(_previewDesc);

        _previewTier = new Label
        {
            HorizontalAlignment = HAlignment.Center,
            Modulate = AccentColor,
        };
        content.AddChild(_previewTier);

        _previewButton = new Button
        {
            MinSize = new Vector2(240, 38),
            MaxSize = new Vector2(240, 38),
            HorizontalAlignment = HAlignment.Center,
        };
        _previewButton.OnPressed += OnPreviewPressed;
        content.AddChild(_previewButton);

        _previewLockButton = new DonateLockButton(new Vector2(240, 38))
        {
            Visible = false,
            HorizontalAlignment = HAlignment.Center,
        };
        content.AddChild(_previewLockButton);

        return panel;
    }

    private Control BuildGrid()
    {
        var panel = new PanelContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.FromHex("#121018").WithAlpha(0.55f),
                BorderColor = AccentColor.WithAlpha(0.15f),
                BorderThickness = new Thickness(1),
                ContentMarginLeftOverride = 12,
                ContentMarginTopOverride = 12,
                ContentMarginRightOverride = 4,
                ContentMarginBottomOverride = 12,
            },
        };

        var scroll = new ScrollContainer
        {
            HorizontalExpand = true,
            VerticalExpand = true,
            HScrollEnabled = false,
            VScrollEnabled = true,
        };
        panel.AddChild(scroll);

        var scrollContent = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 8,
        };
        scroll.AddChild(scrollContent);

        _grid = new GridContainer
        {
            Columns = 3,
            HorizontalExpand = true,
        };
        scrollContent.AddChild(_grid);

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

    public void UpdateState(DonorPetState state)
    {
        _state = state;

        _levelLabel.Text = state.DonorLevel > 0
            ? Loc.GetString("donor-pet-window-level", ("level", state.DonorLevel))
            : Loc.GetString("donor-pet-window-no-donor");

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

        _grid.RemoveAllChildren();
        foreach (var entry in state.Pets)
        {
            if (_prototypes.TryIndex<DonorPetPrototype>(entry.Id, out var petProto))
                _grid.AddChild(CreateCard(petProto, entry));
        }

        _emptyLabel.Visible = state.Pets.Count == 0;
        _emptyLabel.Text = Loc.GetString("donor-pet-window-empty");

        var fallback = state.SelectedPetId
                       ?? state.Pets.FirstOrDefault(p => p.Unlocked)?.Id
                       ?? state.Pets.FirstOrDefault()?.Id;

        if (_previewPetId == null || state.Pets.All(p => p.Id != _previewPetId))
            _previewPetId = fallback;

        ShowPreview(_previewPetId);
    }

    private Control CreateCard(DonorPetPrototype proto, DonorPetEntry entry)
    {
        var selected = entry.Selected;

        var card = new PanelContainer
        {
            MinSize = new Vector2(200, 0),
            MaxSize = new Vector2(200, float.PositiveInfinity),
            Margin = new Thickness(0, 0, 8, 8),
        };
        card.PanelOverride = MakeCardStyle(selected, false);

        var content = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        card.AddChild(content);

        var view = new EntityPrototypeView
        {
            MinSize = new Vector2(0, 120),
            SetSize = new Vector2(170, 120),
            Stretch = SpriteView.StretchMode.Fit,
            HorizontalAlignment = HAlignment.Center,
            Modulate = entry.Unlocked ? Color.White : Color.White.WithAlpha(0.35f),
        };
        view.SetPrototype(proto.Pet);
        content.AddChild(view);

        content.AddChild(new Label
        {
            Text = Loc.GetString(proto.Name),
            StyleClasses = { "LabelHeading" },
            HorizontalAlignment = HAlignment.Center,
            Modulate = entry.Unlocked ? Color.White : Color.White.WithAlpha(0.6f),
            ClipText = true,
        });

        content.AddChild(new Label
        {
            Text = Loc.GetString("donor-pet-tier-label", ("tier", proto.Tier)),
            HorizontalAlignment = HAlignment.Center,
            Modulate = entry.Unlocked ? SubtitleColor : LockedColor.WithAlpha(0.8f),
        });

        if (!entry.Unlocked)
        {
            content.AddChild(new DonateLockButton(new Vector2(176, 32))
            {
                HorizontalAlignment = HAlignment.Center,
            });
        }
        else
        {
            var button = new Button
            {
                MinSize = new Vector2(176, 32),
                MaxSize = new Vector2(176, 32),
                HorizontalAlignment = HAlignment.Center,
            };

            if (entry.Selected)
            {
                button.Text = Loc.GetString("donor-pet-selected");
                button.Disabled = true;
            }
            else
            {
                button.Text = Loc.GetString("donor-pet-select");
                button.OnPressed += _ => _system.SelectPet(proto.ID);
            }

            content.AddChild(button);
        }

        card.OnMouseEntered += _ =>
        {
            if (!selected)
                card.PanelOverride = MakeCardStyle(false, true);
            ShowPreview(proto.ID);
        };
        card.OnMouseExited += _ =>
        {
            if (!selected)
                card.PanelOverride = MakeCardStyle(false, false);
        };

        return card;
    }

    private static StyleBoxFlat MakeCardStyle(bool selected, bool hover)
    {
        return new StyleBoxFlat
        {
            BackgroundColor = selected ? SelectedCardColor : hover ? CardHoverColor : CardBackgroundColor,
            BorderColor = selected ? SelectedBorderColor : Color.Transparent,
            BorderThickness = new Thickness(2),
            ContentMarginLeftOverride = 10,
            ContentMarginTopOverride = 10,
            ContentMarginRightOverride = 10,
            ContentMarginBottomOverride = 10,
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
            _previewView.SetPrototype(null);
            _previewName.Text = Loc.GetString("donor-pet-window-none-selected");
            _previewDesc.SetMessage(Loc.GetString("donor-pet-window-preview-hint"), SubtitleColor);
            _previewTier.Text = string.Empty;
            _previewButton.Visible = true;
            _previewLockButton.Visible = false;
            _previewButton.Disabled = true;
            _previewButton.Text = Loc.GetString("donor-pet-select");
            return;
        }

        _previewPetId = petId;
        _previewView.SetPrototype(proto.Pet);
        _previewName.Text = Loc.GetString(proto.Name);
        _previewDesc.SetMessage(Loc.GetString(proto.Description), SubtitleColor);

        var entry = _state.Pets.FirstOrDefault(p => p.Id == petId);
        var unlocked = entry?.Unlocked == true;
        var selected = entry?.Selected == true;

        _previewTier.Text = unlocked
            ? Loc.GetString("donor-pet-tier-label", ("tier", proto.Tier))
            : Loc.GetString("donor-pet-tier-locked", ("tier", proto.Tier));

        _previewLockButton.Visible = !unlocked;
        _previewButton.Visible = unlocked;
        _previewButton.Disabled = selected;
        _previewButton.Text = selected
            ? Loc.GetString("donor-pet-selected")
            : Loc.GetString("donor-pet-select");
    }
}
