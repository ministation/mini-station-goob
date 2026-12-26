// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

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

    public SectorDeflectorConsoleState(bool powered, float charge, float capacity, int smesCount,
        float radius, int hits, bool typan, float lastHitAge, float powerDraw, bool pirate = false)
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
    }
}
