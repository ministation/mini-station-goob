// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;

namespace Content.Server._Mini.TypanWar;

[RegisterComponent]
public sealed partial class SectorDeflectorComponent : Component
{
    public const float ActivationSpeed = 10f;
    public const float ShieldMargin = 10f;

    // Durability is separate from grid power: HP drains per interception and recovers after a delay.
    public const float StationShieldMinHp = 40_000f;
    public const float StationShieldMaxHp = 120_000f;
    public const float ShuttleShieldMinHp = 4_000f;
    public const float ShuttleShieldMaxHp = 20_000f;
    public const float StationShieldRecoveryTime = 30f;
    public const float ShuttleShieldRecoveryTime = 15f;
    public const float ShieldRecoveryDelay = 5f;

    public const float ShuttleShieldCapacity = 1_800_000f;
    public const float ShuttleShieldRegen = 22_500f;
    public const float HeavyShieldCapacity = 3_000_000f;
    public const float HeavyShieldRegen = 35_000f;
    public const float ShuttleActivationCharge = 100_000f;
    // Shield HP is the primary durability; shuttle grid energy is spent proportionally to HP damage.
    public const float ShuttleEnergyPerHp = 50f;
    public const float ShuttleMeteorHp = 100f;
    public const float ShuttleGrenadeHp = 20f;
    public const float ShuttleHitscanHp = 5f;
    public const float ShuttleCollisionHpFactor = 0.1f;
    public const float ShuttleCollisionMinHp = 5f;
    public const float ShuttleCollisionMaxHp = 1_000f;

    public bool Powered;
    public float Health;
    public float MaxHealth;
    public float RecoveryTime;
    public TimeSpan LastDamage;
    public bool Broken;
    public TimeSpan RecoveryEnd;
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

    public bool IsActive => Powered && !Broken && Health > 0f;

    public static float ComputeMaxHealth(float width, float height, int shuttleTier)
    {
        var area = MathF.Max(0f, width) * MathF.Max(0f, height);
        if (shuttleTier > 0)
            return Math.Clamp(ShuttleShieldMinHp + area * 10f, ShuttleShieldMinHp, ShuttleShieldMaxHp);

        return Math.Clamp(StationShieldMinHp + area * 1.0f, StationShieldMinHp, StationShieldMaxHp);
    }
}
