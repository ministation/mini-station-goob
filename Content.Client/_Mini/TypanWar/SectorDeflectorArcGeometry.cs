// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System;

namespace Content.Client._Mini.TypanWar;

/// <summary>
/// Pure arc geometry for the deflector overlay: where the shield meets a wall, the arc is pinned to the
/// contact sample and a decaying wobble runs along the visible side of the field.
/// </summary>
public static class SectorDeflectorArcGeometry
{
    public const float ContactScale = 1.1f;
    public const float ContactWaveLength = 1.5f;
    public const float ContactWaveNumber = MathF.Tau / ContactWaveLength;
    public const float ContactSpeed = 6.5f;
    public const float ContactDisplacement = 0.22f;
    public const float ContactGlow = 0.6f;
    private const float ContactCutoff = 32f;

    /// <summary>Damped envelope that is zero at the wall contact and peaks at <see cref="ContactScale"/>.</summary>
    public static float ContactEnvelope(float distance)
    {
        if (float.IsNaN(distance) || distance <= 0f || distance >= ContactCutoff)
            return 0f;

        var x = distance / ContactScale;
        return x * MathF.Exp(1f - x);
    }

    /// <summary>
    /// For every open sample, writes the distance along the arc to the nearest solid sample and that sample's angle.
    /// Samples without a solid sample on either side get positive infinity and zero.
    /// </summary>
    public static void FindContactSamples(ReadOnlySpan<bool> solid, float startAngle, float sampleStep, float arcStep,
        Span<float> distance, Span<float> angle)
    {
        var count = solid.Length;
        if (distance.Length < count || angle.Length < count)
            throw new ArgumentException("Output buffers are shorter than the sample count.");

        for (var i = 0; i < count; i++)
        {
            distance[i] = float.PositiveInfinity;
            angle[i] = 0f;
        }

        var lastSolid = -1;
        for (var i = 0; i < count; i++)
        {
            if (solid[i])
            {
                lastSolid = i;
                continue;
            }

            if (lastSolid < 0)
                continue;

            var d = (i - lastSolid) * arcStep;
            if (d < distance[i])
            {
                distance[i] = d;
                angle[i] = startAngle + lastSolid * sampleStep;
            }
        }

        var nextSolid = -1;
        for (var i = count - 1; i >= 0; i--)
        {
            if (solid[i])
            {
                nextSolid = i;
                continue;
            }

            if (nextSolid < 0)
                continue;

            var d = (nextSolid - i) * arcStep;
            if (d < distance[i])
            {
                distance[i] = d;
                angle[i] = startAngle + nextSolid * sampleStep;
            }
        }
    }
}
