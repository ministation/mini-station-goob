// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

[Serializable, NetSerializable]
public enum GuildMallConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class GuildMallConsoleState : BoundUserInterfaceState
{
    public readonly bool ShieldEnabled;
    public readonly bool ShieldPowered;
    public readonly float Charge;
    public readonly float Capacity;
    public readonly int SmesCount;
    public readonly float Radius;
    public readonly float PowerDraw;
    public readonly string CurrentLevel;
    public readonly List<string> Levels;
    public readonly float AnnouncementCooldown;

    public GuildMallConsoleState(bool shieldEnabled, bool shieldPowered, float charge, float capacity,
        int smesCount, float radius, float powerDraw, string currentLevel, List<string> levels,
        float announcementCooldown)
    {
        ShieldEnabled = shieldEnabled;
        ShieldPowered = shieldPowered;
        Charge = charge;
        Capacity = capacity;
        SmesCount = smesCount;
        Radius = radius;
        PowerDraw = powerDraw;
        CurrentLevel = currentLevel;
        Levels = levels;
        AnnouncementCooldown = announcementCooldown;
    }
}

[Serializable, NetSerializable]
public sealed class GuildMallToggleShieldMessage : BoundUserInterfaceMessage
{
}

[Serializable, NetSerializable]
public sealed class GuildMallSetLevelMessage : BoundUserInterfaceMessage
{
    public readonly string Level;

    public GuildMallSetLevelMessage(string level)
    {
        Level = level;
    }
}

[Serializable, NetSerializable]
public sealed class GuildMallAnnounceMessage : BoundUserInterfaceMessage
{
    public readonly string Template;
    public readonly string Custom;

    public GuildMallAnnounceMessage(string template, string custom)
    {
        Template = template;
        Custom = custom;
    }
}
