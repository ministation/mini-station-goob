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
    public bool Powered { get; }
    public float Charge { get; }
    public float Capacity { get; }
    public int SmesCount { get; }
    public float Radius { get; }
    public int Hits { get; }
    public bool Typan { get; }
    public float LastHitAge { get; }
    public float PowerDraw { get; }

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
