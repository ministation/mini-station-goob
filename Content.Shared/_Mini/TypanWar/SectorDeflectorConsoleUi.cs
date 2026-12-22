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
    public readonly float LastHitAge;
    public readonly float PowerDraw;

    public SectorDeflectorConsoleState(bool powered, float charge, float capacity, int smesCount,
        float radius, int hits, bool typan, float lastHitAge, float powerDraw)
    {
        Powered = powered;
        Charge = charge;
        Capacity = capacity;
        SmesCount = smesCount;
        Radius = radius;
        Hits = hits;
        Typan = typan;
        LastHitAge = lastHitAge;
        PowerDraw = powerDraw;
    }
}
