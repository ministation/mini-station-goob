// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.TypanWar;

[Serializable, NetSerializable]
public enum SectorDeflectorConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SectorDeflectorConsoleState : BoundUserInterfaceState
{
    public readonly bool Powered;
    public readonly float Charge;
    public readonly float Capacity;
    public readonly int SmesCount;
    public readonly float Radius;
    public readonly int Hits;
    public readonly bool Typan;
    public readonly bool Pirate;
    public readonly float LastHitAge;
    public readonly float PowerDraw;
    public readonly bool Active;
    public readonly float Health;
    public readonly float MaxHealth;
    public readonly float RecoveryTime;
    public readonly float RecoveryRemaining;

    public SectorDeflectorConsoleState(bool powered, float charge, float capacity, int smesCount,
        float radius, int hits, bool typan, float lastHitAge, float powerDraw, bool pirate = false,
        bool active = false, float health = 0f, float maxHealth = 0f, float recoveryTime = 0f,
        float recoveryRemaining = 0f)
    {
        Powered = powered;
        Charge = charge;
        Capacity = capacity;
        SmesCount = smesCount;
        Radius = radius;
        Hits = hits;
        Typan = typan;
        Pirate = pirate;
        LastHitAge = lastHitAge;
        PowerDraw = powerDraw;
        Active = active;
        Health = health;
        MaxHealth = maxHealth;
        RecoveryTime = recoveryTime;
        RecoveryRemaining = recoveryRemaining;
    }
}
