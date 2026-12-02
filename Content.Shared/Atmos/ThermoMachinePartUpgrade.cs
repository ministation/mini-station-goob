// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

namespace Content.Shared.Atmos;

/// <summary>
/// Shared calculations for upgrading temperature-changing machines with stock parts.
/// </summary>
public static class ThermoMachinePartUpgrade
{
    /// <summary>
    /// Lower safety bound. Never allow a target below the cosmic microwave background.
    /// </summary>
    public const float HardMinTemperature = Atmospherics.TCMB;

    /// <summary>
    /// Upper safety bound. Keeps part scaling from producing non-finite or absurd targets.
    /// </summary>
    public const float HardMaxTemperature = 10000f;

    /// <summary>
    /// Upper safety bound for the effective heat capacity.
    /// </summary>
    public const float HardMaxHeatCapacity = 1_000_000f;

    /// <summary>
    /// Number of extra laser/matter-bin levels above the first tier.
    /// </summary>
    public static float GetTierBonus(float tier)
    {
        if (!float.IsFinite(tier))
            return 0f;

        return MathF.Max(0f, tier - 1f);
    }

    /// <summary>
    /// Calculates the effective heat capacity. Each matter bin level multiplies the
    /// previous value by <paramref name="multiplier"/>.
    /// </summary>
    public static float CalculateHeatCapacity(float baseHeatCapacity, float matterBinTier, float multiplier)
    {
        if (!float.IsFinite(baseHeatCapacity))
            baseHeatCapacity = 0f;

        if (!float.IsFinite(multiplier))
            multiplier = 1f;

        var result = MathF.Max(0f, baseHeatCapacity) *
                     MathF.Pow(MathF.Max(1f, multiplier), GetTierBonus(matterBinTier));

        if (!float.IsFinite(result))
            result = HardMaxHeatCapacity;

        return Math.Clamp(result, 0f, HardMaxHeatCapacity);
    }

    /// <summary>
    /// Calculates the effective target temperature range for a micro-laser tier.
    /// </summary>
    public static void GetTemperatureRange(
        float baseMinTemperature,
        float baseMaxTemperature,
        float microLaserTier,
        float minTemperaturePerTier,
        float maxTemperaturePerTier,
        out float minTemperature,
        out float maxTemperature)
    {
        if (!float.IsFinite(baseMinTemperature))
            baseMinTemperature = HardMinTemperature;

        if (!float.IsFinite(baseMaxTemperature))
            baseMaxTemperature = HardMaxTemperature;

        if (!float.IsFinite(minTemperaturePerTier))
            minTemperaturePerTier = 0f;

        if (!float.IsFinite(maxTemperaturePerTier))
            maxTemperaturePerTier = 0f;

        var bonus = GetTierBonus(microLaserTier);
        minTemperature = Math.Clamp(
            baseMinTemperature - bonus * MathF.Max(0f, minTemperaturePerTier),
            HardMinTemperature,
            HardMaxTemperature);
        maxTemperature = Math.Clamp(
            baseMaxTemperature + bonus * MathF.Max(0f, maxTemperaturePerTier),
            HardMinTemperature,
            HardMaxTemperature);

        if (maxTemperature < minTemperature)
            maxTemperature = minTemperature;
    }

    /// <summary>
    /// Keeps a target temperature inside the effective range and global safety bounds.
    /// </summary>
    public static float ClampTargetTemperature(float targetTemperature, float minTemperature, float maxTemperature)
    {
        if (!float.IsFinite(targetTemperature))
            targetTemperature = Atmospherics.T20C;

        if (!float.IsFinite(minTemperature))
            minTemperature = HardMinTemperature;

        if (!float.IsFinite(maxTemperature))
            maxTemperature = HardMaxTemperature;

        minTemperature = Math.Clamp(minTemperature, HardMinTemperature, HardMaxTemperature);
        maxTemperature = Math.Clamp(maxTemperature, minTemperature, HardMaxTemperature);

        return Math.Clamp(targetTemperature, minTemperature, maxTemperature);
    }
}
