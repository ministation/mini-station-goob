// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Shared._Mini.TypanWar;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Mini.TypanWar;

public sealed class GuildMallConsoleWindow : DefaultWindow
{
    private readonly Label _shieldStatus = new();
    private readonly Label _shieldDetails = new();
    private readonly Label _shieldHealth = new();
    private readonly Label _draw = new();
    private readonly Button _shieldButton = new();
    private readonly Label _code = new();
    private readonly OptionButton _levelSelector = new();
    private readonly Button _setLevelButton = new();
    private readonly Button _announceMeeting = new();
    private readonly Button _announceEvacuation = new();
    private readonly Button _announceClear = new();
    private readonly LineEdit _customEdit = new();
    private readonly Button _announceCustom = new();
    private readonly Label _cooldown = new();

    private string? _selectedLevel;
    private string _lastCurrentLevel = string.Empty;
    private string _levelsSignature = string.Empty;

    public event Action? ToggleShieldRequested;
    public event Action<string>? SetLevelRequested;
    public event Action<string, string>? AnnounceRequested;

    public GuildMallConsoleWindow()
    {
        Title = Loc.GetString("guild-mall-console-title");
        MinSize = new Vector2(420, 340);

        var box = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(12),
            SeparationOverride = 6,
        };

        box.AddChild(_shieldStatus);
        box.AddChild(_shieldDetails);
        box.AddChild(_shieldHealth);
        box.AddChild(_draw);
        _shieldButton.Text = Loc.GetString("guild-mall-console-shield-disable");
        _shieldButton.OnPressed += _ => ToggleShieldRequested?.Invoke();
        box.AddChild(_shieldButton);

        box.AddChild(_code);

        var codeRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        _levelSelector.HorizontalExpand = true;
        _levelSelector.MinSize = new Vector2(160, 0);
        _levelSelector.OnItemSelected += args =>
        {
            _levelSelector.SelectId(args.Id);
            if (_levelSelector.GetItemMetadata(args.Id) is string level)
                _selectedLevel = level;
        };
        codeRow.AddChild(_levelSelector);

        _setLevelButton.Text = Loc.GetString("guild-mall-console-code-set");
        _setLevelButton.OnPressed += _ =>
        {
            if (_selectedLevel != null)
                SetLevelRequested?.Invoke(_selectedLevel);
        };
        codeRow.AddChild(_setLevelButton);
        box.AddChild(codeRow);

        box.AddChild(new Label
        {
            Text = Loc.GetString("guild-mall-console-announcements"),
            StyleClasses = { "LabelHeading" },
        });

        _announceMeeting.Text = Loc.GetString("guild-mall-console-announce-meeting");
        _announceMeeting.OnPressed += _ => AnnounceRequested?.Invoke("meeting", string.Empty);
        box.AddChild(_announceMeeting);

        _announceEvacuation.Text = Loc.GetString("guild-mall-console-announce-evacuation");
        _announceEvacuation.OnPressed += _ => AnnounceRequested?.Invoke("evacuation", string.Empty);
        box.AddChild(_announceEvacuation);

        _announceClear.Text = Loc.GetString("guild-mall-console-announce-clear");
        _announceClear.OnPressed += _ => AnnounceRequested?.Invoke("clear", string.Empty);
        box.AddChild(_announceClear);

        var customRow = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 6,
        };
        _customEdit.HorizontalExpand = true;
        _customEdit.PlaceHolder = Loc.GetString("guild-mall-console-announce-custom");
        customRow.AddChild(_customEdit);

        _announceCustom.Text = Loc.GetString("guild-mall-console-announce-send");
        _announceCustom.OnPressed += _ =>
        {
            var text = _customEdit.Text.Trim();
            if (text.Length == 0)
                return;

            AnnounceRequested?.Invoke(string.Empty, text);
            _customEdit.Text = string.Empty;
        };
        customRow.AddChild(_announceCustom);
        box.AddChild(customRow);

        box.AddChild(_cooldown);
        Contents.AddChild(box);
    }

    public void UpdateState(GuildMallConsoleState state)
    {
        _shieldStatus.Text = Loc.GetString("guild-mall-console-shield",
            ("status", Loc.GetString(state.ShieldActive ? "guild-mall-console-shield-on"
                : state.ShieldPowered ? "guild-mall-console-shield-overloaded" : "guild-mall-console-shield-off")));
        _shieldDetails.Text = Loc.GetString("guild-mall-console-charge",
            ("charge", FormatEnergy(state.Charge)), ("capacity", FormatEnergy(state.Capacity)));
        _shieldHealth.Text = state.ShieldRecoveryRemaining > 0f
            ? Loc.GetString("sector-deflector-console-health-recovery",
                ("health", $"{state.ShieldHealth:0}"), ("max", $"{state.ShieldMaxHealth:0}"),
                ("seconds", $"{state.ShieldRecoveryRemaining:0}"))
            : Loc.GetString("sector-deflector-console-health",
                ("health", $"{state.ShieldHealth:0}"), ("max", $"{state.ShieldMaxHealth:0}"));
        _draw.Text = Loc.GetString("guild-mall-console-draw", ("power", $"{state.PowerDraw / 1000f:0.#}"));
        _shieldButton.Text = Loc.GetString(state.ShieldEnabled ? "guild-mall-console-shield-disable" : "guild-mall-console-shield-enable");

        var currentName = Loc.TryGetString($"alert-level-{state.CurrentLevel}", out var locName)
            ? locName
            : state.CurrentLevel;
        _code.Text = Loc.GetString("guild-mall-console-code", ("code", currentName));

        var signature = string.Join(",", state.Levels);
        if (signature != _levelsSignature)
        {
            _levelsSignature = signature;
            _levelSelector.Clear();
            foreach (var level in state.Levels)
            {
                var name = Loc.TryGetString($"alert-level-{level}", out var levelName) ? levelName : level;
                _levelSelector.AddItem(name);
                _levelSelector.SetItemMetadata(_levelSelector.ItemCount - 1, level);
            }

            _selectedLevel = null;
        }

        if (_selectedLevel == null || state.CurrentLevel != _lastCurrentLevel)
        {
            if (state.Levels.Contains(state.CurrentLevel))
                _selectedLevel = state.CurrentLevel;
            else if (state.Levels.Count > 0)
                _selectedLevel = state.Levels[0];
        }

        _lastCurrentLevel = state.CurrentLevel;
        if (_selectedLevel != null)
        {
            var index = state.Levels.IndexOf(_selectedLevel);
            if (index >= 0)
                _levelSelector.SelectId(index);
        }

        _setLevelButton.Disabled = _selectedLevel == null || state.Levels.Count == 0;

        var onCooldown = state.AnnouncementCooldown > 0f;
        _announceMeeting.Disabled = onCooldown;
        _announceEvacuation.Disabled = onCooldown;
        _announceClear.Disabled = onCooldown;
        _announceCustom.Disabled = onCooldown;
        _cooldown.Text = onCooldown
            ? Loc.GetString("guild-mall-console-announce-cooldown", ("seconds", $"{state.AnnouncementCooldown:0}"))
            : string.Empty;
    }

    private static string FormatEnergy(float joules)
    {
        if (joules >= 1_000_000f)
            return Loc.GetString("sector-deflector-console-mj", ("value", $"{joules / 1_000_000f:0.00}"));

        return Loc.GetString("sector-deflector-console-kj", ("value", $"{joules / 1000f:0}"));
    }
}
