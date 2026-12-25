// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.AlertLevel;
using Content.Server.Chat.Systems;
using Content.Server.Spawners.Components;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class GuildMallManagerComponent : Component
{
}

[RegisterComponent]
public sealed partial class DeflectorGeneratorComponent : Component
{
    public bool Enabled = true;
}

[RegisterComponent]
public sealed partial class GuildMallConsoleComponent : Component
{
    public TimeSpan NextAnnouncement;
}

public sealed class GuildMallSystem : EntitySystem
{
    public const float AnnouncementCooldown = 15f;

    private static readonly Dictionary<string, string> AnnouncementTemplates = new()
    {
        ["meeting"] = "mall-meeting",
        ["evacuation"] = "mall-evacuation",
        ["clear"] = "mall-clear",
    };

    [Dependency] private readonly ChatSystem _chatSystem = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly SectorDeflectorPowerSystem _power = default!;
    [Dependency] private readonly AlertLevelSystem _alertLevel = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AlertLevelComponent, ComponentStartup>(OnSectorAlertStarted);
        SubscribeLocalEvent<AdventurerOutpostComponent, ComponentStartup>(OnOutpostStarted);
    }

    private void OnSectorAlertStarted(Entity<AlertLevelComponent> ent, ref ComponentStartup args)
    {
        EnsureSectorAlert(ent.Owner);
    }

    private void OnOutpostStarted(Entity<AdventurerOutpostComponent> ent, ref ComponentStartup args)
    {
        EnsureSectorAlert(ent.Owner);
    }

    /// <summary>
    /// Makes sure an outpost grid has its alert level prototype resolved. AlertLevelSystem only
    /// initializes AlertLevelComponent on station entities, not on outpost grids.
    /// </summary>
    public AlertLevelComponent? EnsureSectorAlert(EntityUid grid)
    {
        if (!HasComp<AdventurerOutpostComponent>(grid) || !TryComp<AlertLevelComponent>(grid, out var alert))
            return null;

        if (alert.AlertLevels == null)
        {
            if (string.IsNullOrEmpty(alert.AlertLevelPrototype.Id) ||
                !_proto.TryIndex(alert.AlertLevelPrototype, out AlertLevelPrototype? levels))
            {
                if (!_proto.TryIndex(AlertLevelSystem.DefaultAlertLevelSet, out levels))
                    return null;

                alert.AlertLevelPrototype = AlertLevelSystem.DefaultAlertLevelSet;
            }

            alert.AlertLevels = levels;
            var defaultLevel = string.IsNullOrEmpty(levels.DefaultLevel)
                ? levels.Levels.Keys.FirstOrDefault()
                : levels.DefaultLevel;
            if (!string.IsNullOrEmpty(defaultLevel))
                alert.CurrentLevel = defaultLevel;
        }

        return alert;
    }

    public string GetSectorLevel(EntityUid grid)
    {
        return EnsureSectorAlert(grid)?.CurrentLevel ?? string.Empty;
    }

    public List<string> GetSectorLevels(EntityUid grid)
    {
        var levels = new List<string>();
        var alert = EnsureSectorAlert(grid);
        if (alert?.AlertLevels == null)
            return levels;

        foreach (var (id, detail) in alert.AlertLevels.Levels)
        {
            if (detail.Selectable)
                levels.Add(id);
        }

        return levels;
    }

    public bool TrySetSectorLevel(EntityUid grid, string level)
    {
        var alert = EnsureSectorAlert(grid);
        if (alert?.AlertLevels == null ||
            !alert.AlertLevels.Levels.TryGetValue(level, out var detail) ||
            !detail.Selectable)
        {
            return false;
        }

        if (alert.CurrentLevel == level)
            return true;

        _alertLevel.SetLevel(grid, level, playSound: false, announce: false, force: true);
        if (alert.CurrentLevel != level)
            return false;

        var name = Loc.TryGetString($"alert-level-{level}", out var locName) ? locName.ToLower() : level.ToLower();
        var announcement = Loc.TryGetString(detail.Announcement, out var locAnnouncement)
            ? locAnnouncement
            : detail.Announcement;
        var text = Loc.GetString("guild-mall-code-announcement", ("name", name), ("announcement", announcement));
        var filter = Filter.BroadcastGrid(grid);
        _chatSystem.DispatchFilteredAnnouncement(filter, text, source: grid, sender: MetaData(grid).EntityName,
            playSound: false, colorOverride: detail.Color);
        if (detail.Sound != null)
            _chatSystem.SendGlobalSound(detail.Sound, filter);
        return true;
    }

    public bool IsShieldEnabled(EntityUid grid)
    {
        var generator = FindGenerator(grid);
        return generator != null && Comp<DeflectorGeneratorComponent>(generator.Value).Enabled;
    }

    public bool TryToggleShield(EntityUid grid)
    {
        var generator = FindGenerator(grid);
        if (generator == null)
            return false;

        var enabled = !Comp<DeflectorGeneratorComponent>(generator.Value).Enabled;
        var query = EntityQueryEnumerator<DeflectorGeneratorComponent, TransformComponent>();
        while (query.MoveNext(out _, out var generatorComp, out var xform))
        {
            if (xform.GridUid == grid && xform.Anchored)
                generatorComp.Enabled = enabled;
        }

        if (TryComp<SectorDeflectorComponent>(grid, out var shield))
        {
            var powered = _power.TryPower(grid, shield);
            Announce(grid, Loc.GetString(powered ? "mall-shield-active" : "mall-shield-inactive"));
        }

        return true;
    }

    public bool TryAnnounce(EntityUid grid, string template, string custom, GuildMallConsoleComponent console)
    {
        if (_timing.CurTime < console.NextAnnouncement)
            return false;

        string message;
        if (AnnouncementTemplates.TryGetValue(template, out var key))
        {
            message = Loc.GetString(key);
        }
        else
        {
            var maxLength = _cfg.GetCVar(CCVars.ChatMaxAnnouncementLength);
            message = SharedChatSystem.SanitizeAnnouncement(custom, maxLength);
            if (string.IsNullOrWhiteSpace(message))
                return false;
        }

        console.NextAnnouncement = _timing.CurTime + TimeSpan.FromSeconds(AnnouncementCooldown);
        Announce(grid, message);
        return true;
    }

    private EntityUid? FindGenerator(EntityUid grid)
    {
        var generators = EntityQueryEnumerator<DeflectorGeneratorComponent, TransformComponent>();
        while (generators.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.GridUid == grid && transform.Anchored)
                return uid;
        }

        return null;
    }

    public void Announce(EntityUid grid, string message)
    {
        var filter = Filter.BroadcastGrid(grid);
        // DispatchFilteredAnnouncement plays its sound on Filter.Broadcast, so play it on the grid separately.
        _chatSystem.DispatchFilteredAnnouncement(filter, message, source: grid,
            sender: Loc.GetString("guild-mall-sender"), playSound: false);
        var sound = new SoundPathSpecifier(ChatSystem.DefaultAnnouncementSound);
        sound.Params = sound.Params.WithVolume(-2);
        _chatSystem.SendGlobalSound(sound, filter);
    }
}
