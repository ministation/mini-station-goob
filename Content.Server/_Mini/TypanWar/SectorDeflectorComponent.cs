// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class SectorDeflectorComponent : Component
{
    public const float ActivationSpeed = 10f;
    public const float ShieldMargin = 10f;

    public const float ShuttleShieldCapacity = 2_000_000f;
    public const float ShuttleShieldRegen = 25_000f;
    public const float ShuttleActivationCharge = 100_000f;
    public const float ShuttleDamageCost = 1_000f;
    public const float ShuttleMeteorCost = 100_000f;
    public const float ShuttleGrenadeCost = 20_000f;
    public const float ShuttleHitscanCost = 5_000f;
    public const float ShuttleCollisionCostFactor = 100f;
    public const float ShuttleCollisionMinCost = 5_000f;
    public const float ShuttleCollisionMaxCost = 1_000_000f;

    public bool Powered;
    public float Charge;
    public float Capacity;
    public float BufferCharge;
    public float BufferCapacity;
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
    [DataField]
    public bool Pirate;
    public int Hits;
    public TimeSpan LastHit;
}
