// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Numerics;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class SectorDeflectorComponent : Component
{
    public const float ActivationSpeed = 10f;
    public const float ShieldMargin = 8f;

    public bool Powered;
    public float Charge;
    public float Capacity;
    public int SmesCount;
    public float Radius;
    public Vector2 Center;
    [DataField]
    public bool Typan;

    // Zero denotes the external station or outpost installation.
    [DataField]
    public int ShuttleTier;

    [DataField]
    public bool Outpost;
    public int Hits;
    public TimeSpan LastHit;
}
