// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: LicenseRef-tgstation-1.0

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Resources;
using Content.Shared._Mini.CustomGhost;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client._Mini.CustomGhost;

public sealed class GhostShopWindow : DefaultWindow
{
    private static readonly Color WindowBackgroundColor = Color.FromHex("#0e0c14");
    private static readonly Color HeroPanelColor = Color.FromHex("#1a1622").WithAlpha(0.95f);
    private static readonly Color AccentColor = Color.FromHex("#8c7da8");
    private static readonly Color SubtitleColor = Color.FromHex("#8b949e");
    private static readonly Color CardBackgroundColor = Color.FromHex("#1e1a26").WithAlpha(0.9f);
    private static readonly Color CardHoverColor = Color.FromHex("#262133").WithAlpha(0.95f);
    private static readonly Color SelectedCardColor = Color.FromHex("#1e4d3a").WithAlpha(0.75f);
    private static readonly Color SelectedBorderColor = Color.FromHex("#3fb950").WithAlpha(0.85f);

    private const string CoinIconPath = "/Textures/_Mini/Interface/Coin.png";

    private const float CardWidth = 220f;
    private const float CardHeight = 260f;
    private const float CardIconSize = 140f;
    private const float PreviewIconSize = 200f;
    private const float PreviewPanelWidth = 290f;

    /// <summary>Иконка идущих часов для таймера тем за наигранное время.</summary>
    private static readonly SpriteSpecifier ClockIcon = new SpriteSpecifier.Rsi(
        new ResPath("/Textures/_Mini/Interface/daily_rewards.rsi"), "clock_animated");

    private readonly GhostShopSystem _system;
    private readonly Texture _coinTexture;

    private Label _balanceValueLabel = null!;
    internal BoxContainer BalanceBox { get; private set; } = null!;
    private Label _selectedLabel = null!;
    private Label _statusLabel = null!;
    private PanelContainer _previewIconHost = null!;
    private Label _previewName = null!;
    private RichTextLabel _previewDesc = null!;
    private CenterContainer _previewActionHost = null!;
    private BoxContainer _cardsRow = null!;
    private ScrollContainer _scroll = null!;

    private GhostShopStateEvent? _state;
    private readonly List<ThemeCard> _cards = new();
    private ThemeCard? _hoveredCard;

    /// <summary>Хэллоуинское наигранное время с сервера, секунды (синхронизируется каждым состоянием).</summary>
    private double _playtimeSeconds;
    private double _tickAccumulator;

    /// <summary>Метка таймера в карточке темы за наигранное время -> сколько всего секунд нужно набрать.</summary>
    private readonly List<(Label Label, double RequiredSeconds)> _timerLabels = new();
    private Label? _previewTimerLabel;
    private double _previewTimerSeconds;

    public GhostShopWindow(GhostShopSystem system)
    {
        _system = system;
        _coinTexture = IoCManager.Resolve<IResourceCache>().GetTexture(CoinIconPath);

        Title = Loc.GetString("ghost-shop-window-subtitle");
        MinSize = new Vector2(820, 520);
        MaxSize = new Vector2(1000, float.PositiveInfinity);
        SetSize = new Vector2(820, 560);

        var root = new HoverRoot
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 10,
            Margin = new Thickness(16, 10),
        };
        root.OnFrame = args =>
        {
            UpdateHover();
            UpdateTimers(args.DeltaSeconds);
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
            Orientation = LayoutOrientation.Horizontal,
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

    public void UpdateState(GhostShopStateEvent state)
    {
        _state = state;
        _balanceValueLabel.Text = state.Balance.ToString();

        _statusLabel.Visible = !string.IsNullOrEmpty(state.Error);
        _statusLabel.Text = state.Error ?? "";

        // Сервер прислал свежий счётчик - локальный тик таймера стартует от него.
        _playtimeSeconds = state.PlaytimeSeconds;
        _timerLabels.Clear();

        var selected = state.Themes.FirstOrDefault(theme => theme.Selected) ?? state.Themes.FirstOrDefault();
        _selectedLabel.Text = selected != null
            ? Loc.GetString("ghost-shop-selected", ("name", selected.Name))
            : string.Empty;

        _cards.Clear();
        _hoveredCard = null;
        _cardsRow.RemoveAllChildren();
        foreach (var entry in state.Themes)
            _cardsRow.AddChild(CreateThemeCard(entry));

        ShowPreview(selected?.Id);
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
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 4,
        };
        panel.AddChild(content);

        var titleRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 16,
        };
        content.AddChild(titleRow);

        titleRow.AddChild(new Label
        {
            Text = Loc.GetString("ghost-shop-window-subtitle"),
            StyleClasses = { "LabelBig" },
            Modulate = Color.White,
            HorizontalExpand = true,
        });

        var balanceBox = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 6,
            VerticalAlignment = VAlignment.Center,
        };
        balanceBox.AddChild(new Label
        {
            Text = Loc.GetString("ghost-shop-balance-label"),
            Modulate = SubtitleColor,
        });

        _balanceValueLabel = new Label
        {
            Modulate = AccentColor,
        };
        balanceBox.AddChild(_balanceValueLabel);

        balanceBox.AddChild(new TextureRect
        {
            Texture = _coinTexture,
            MinSize = new Vector2(16, 16),
            MaxSize = new Vector2(16, 16),
            TextureScale = new Vector2(0.3f, 0.3f),
            VerticalAlignment = VAlignment.Center,
        });
        titleRow.AddChild(balanceBox);
        BalanceBox = balanceBox;

        content.AddChild(new Label
        {
            Text = Loc.GetString("ghost-shop-hero-subtitle"),
            Modulate = SubtitleColor,
        });

        var selectedRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            Margin = new Thickness(0, 4, 0, 0),
        };
        content.AddChild(selectedRow);

        _selectedLabel = new Label
        {
            Modulate = Color.White,
            VerticalAlignment = VAlignment.Center,
        };
        selectedRow.AddChild(_selectedLabel);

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
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 8,
        };
        panel.AddChild(content);

        _previewIconHost = CreateIconSlot(PreviewIconSize);
        content.AddChild(_previewIconHost);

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

        _previewActionHost = new CenterContainer();
        content.AddChild(_previewActionHost);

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

        _cardsRow = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 10,
            VerticalAlignment = VAlignment.Top,
        };
        _scroll.AddChild(_cardsRow);

        return panel;
    }

    private static PanelContainer CreateIconSlot(float size)
    {
        return new PanelContainer
        {
            MinSize = new Vector2(size, size),
            MaxSize = new Vector2(size, size),
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            PanelOverride = new StyleBoxFlat { BackgroundColor = Color.Transparent },
        };
    }

    private void SetIcon(PanelContainer slot, GhostThemeEntry entry)
    {
        slot.RemoveAllChildren();

        var specifier = _system.GetIconSpecifier(entry.IconRsiPath, entry.IconRsiState);
        if (specifier == null)
        {
            slot.AddChild(new Label
            {
                Text = "?",
                Modulate = Color.White,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            });
            return;
        }

        var icon = new AnimatedTextureRect
        {
            HorizontalAlignment = HAlignment.Stretch,
            VerticalAlignment = VAlignment.Stretch,
        };
        icon.DisplayRect.Stretch = TextureRect.StretchMode.KeepAspectCentered;
        icon.SetFromSpriteSpecifier(specifier);
        slot.AddChild(icon);
    }

    /// <summary>Идущие часы (RSI-анимация 64 px), ужатые до размера строки кнопки.</summary>
    private static Control CreateClockIcon()
    {
        var slot = new Control
        {
            MinSize = new Vector2(16, 16),
            MaxSize = new Vector2(16, 16),
            VerticalAlignment = VAlignment.Center,
        };

        var clock = new AnimatedTextureRect
        {
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
        };
        clock.SetFromSpriteSpecifier(ClockIcon);
        clock.DisplayRect.TextureScale = new Vector2(0.25f, 0.25f);
        slot.AddChild(clock);
        return slot;
    }

    private static Label CreateButtonLabel(string text, Color color)
    {
        return new Label
        {
            Text = text,
            Modulate = color,
            StyleClasses = { "LabelHeading" },
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };
    }

    /// <summary>Общая кнопка действия для карточки и превью: одна и та же логика покупки, выбора и таймера.</summary>
    private Button CreateActionButton(GhostThemeEntry entry, Vector2 size, bool preview)
    {
        var button = new Button
        {
            MinSize = size,
            MaxSize = size,
        };
        button.Label.Visible = false;

        var content = new BoxContainer
        {
            Orientation = LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            HorizontalAlignment = HAlignment.Center,
            VerticalAlignment = VAlignment.Center,
            MouseFilter = MouseFilterMode.Ignore,
        };

        if (entry.Owned && entry.Selected)
        {
            button.Disabled = true;
            content.AddChild(CreateButtonLabel(Loc.GetString("ghost-shop-btn-selected"), Color.White));
        }
        else if (entry.Owned)
        {
            button.OnPressed += _ => _system.RequestSelect(entry.Id);
            content.AddChild(CreateButtonLabel(Loc.GetString("ghost-shop-btn-select"), Color.White));
        }
        else if (entry.PlaytimeHours > 0)
        {
            // Тема за наигранное время: пока часы не набраны - тикающий таймер остатка,
            // после набора - кнопка "Собрать". Монеты не участвуют.
            var requiredSeconds = entry.PlaytimeHours * 3600.0;
            var remaining = requiredSeconds - _playtimeSeconds;

            if (remaining > 0)
            {
                button.Disabled = true;
                content.AddChild(CreateClockIcon());
                var timerLabel = CreateButtonLabel(FormatPlaytimeLeft(remaining), Color.White);
                content.AddChild(timerLabel);

                if (preview)
                {
                    _previewTimerLabel = timerLabel;
                    _previewTimerSeconds = requiredSeconds;
                }
                else
                {
                    _timerLabels.Add((timerLabel, requiredSeconds));
                }
            }
            else
            {
                button.OnPressed += _ =>
                {
                    button.Disabled = true;
                    _system.RequestBuy(entry.Id);
                };
                content.AddChild(CreateButtonLabel(Loc.GetString("ghost-shop-btn-claim"), SelectedBorderColor));
            }
        }
        else
        {
            button.OnPressed += _ =>
            {
                button.Disabled = true;
                _system.RequestBuy(entry.Id);
            };
            content.AddChild(CreateButtonLabel(entry.Price.ToString(), Color.White));
            content.AddChild(new TextureRect
            {
                Texture = _coinTexture,
                MinSize = new Vector2(16, 16),
                MaxSize = new Vector2(16, 16),
                TextureScale = new Vector2(0.4f, 0.4f),
                Stretch = TextureRect.StretchMode.KeepCentered,
                VerticalAlignment = VAlignment.Center,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }

        button.AddChild(content);
        return button;
    }

    private Control CreateThemeCard(GhostThemeEntry entry)
    {
        var card = new PanelContainer
        {
            MinSize = new Vector2(CardWidth, CardHeight),
            MaxSize = new Vector2(CardWidth, CardHeight),
            VerticalAlignment = VAlignment.Top,
        };
        card.PanelOverride = MakeCardStyle(entry.Selected, false);

        var content = new BoxContainer
        {
            Orientation = LayoutOrientation.Vertical,
            SeparationOverride = 6,
        };
        card.AddChild(content);

        var iconSlot = CreateIconSlot(CardIconSize);
        SetIcon(iconSlot, entry);
        content.AddChild(iconSlot);

        content.AddChild(new Label
        {
            Text = entry.Name,
            StyleClasses = { "FontBold" },
            Modulate = Color.White,
            HorizontalAlignment = HAlignment.Stretch,
            Align = Label.AlignMode.Center,
            ClipText = true,
            MaxWidth = CardWidth - 16,
        });

        // Прижимает кнопку к низу карточки, чтобы карточки призраков и питомцев были одной высоты и стиля.
        content.AddChild(new Control { VerticalExpand = true });

        var button = CreateActionButton(entry, new Vector2(176, 30), preview: false);
        button.HorizontalAlignment = HAlignment.Center;
        content.AddChild(button);

        _cards.Add(new ThemeCard
        {
            Card = card,
            Entry = entry,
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

    private void UpdateHover()
    {
        if (_state == null || _cards.Count == 0)
            return;

        var mouse = UserInterfaceManager.MousePositionScaled.Position;
        ThemeCard? hovered = null;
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

        if (_hoveredCard != null)
            _hoveredCard.Card.PanelOverride = MakeCardStyle(_hoveredCard.Entry.Selected, false);

        _hoveredCard = hovered;

        if (_hoveredCard != null)
        {
            _hoveredCard.Card.PanelOverride = MakeCardStyle(_hoveredCard.Entry.Selected, true);
        }
    }

    private void ShowPreview(string? themeId)
    {
        _previewTimerLabel = null;
        _previewTimerSeconds = 0;
        _previewActionHost.RemoveAllChildren();
        _previewIconHost.RemoveAllChildren();

        var entry = themeId != null ? _state?.Themes.FirstOrDefault(theme => theme.Id == themeId) : null;
        if (entry == null)
        {
            _previewName.Text = string.Empty;
            _previewDesc.SetMessage(string.Empty, SubtitleColor);
            return;
        }

        SetIcon(_previewIconHost, entry);
        _previewName.Text = entry.Name;
        _previewDesc.SetMessage(entry.Description, SubtitleColor);
        _previewActionHost.AddChild(CreateActionButton(entry, new Vector2(240, 34), preview: true));
    }

    /// <summary>Таймер без подписи: 10:00:00, рядом в карточке идут часы.</summary>
    private static string FormatPlaytimeLeft(double secondsLeft)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, secondsLeft));
        return ts.TotalHours >= 1
            ? $"{(int) ts.TotalHours}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes}:{ts.Seconds:00}";
    }

    /// <summary>
    /// Тикает локальный таймер раз в секунду; истина приходит с сервера при каждом обновлении окна.
    /// Обновляет и карточки, и превью: сама вкладка встраивается в общее окно и не получает FrameUpdate.
    /// </summary>
    private void UpdateTimers(double deltaSeconds)
    {
        if (_timerLabels.Count == 0 && _previewTimerLabel == null)
            return;

        _tickAccumulator += deltaSeconds;
        if (_tickAccumulator < 1)
            return;

        _tickAccumulator -= 1;
        _playtimeSeconds = Math.Max(0, _playtimeSeconds - 1);

        foreach (var (label, required) in _timerLabels)
            label.Text = FormatPlaytimeLeft(required - _playtimeSeconds);

        if (_previewTimerLabel != null)
            _previewTimerLabel.Text = FormatPlaytimeLeft(_previewTimerSeconds - _playtimeSeconds);
    }

    private sealed class ThemeCard
    {
        public PanelContainer Card = null!;
        public GhostThemeEntry Entry = null!;
    }

    /// <summary>
    /// The window itself is not in the control tree when embedded as a shop tab, so the visible root
    /// owns the per-frame hover and timer checks.
    /// </summary>
    private sealed class HoverRoot : BoxContainer
    {
        public Action<FrameEventArgs>? OnFrame;

        protected override void FrameUpdate(FrameEventArgs args)
        {
            base.FrameUpdate(args);
            OnFrame?.Invoke(args);
        }
    }
}
