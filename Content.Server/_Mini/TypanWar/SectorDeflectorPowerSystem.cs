// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Spawners.Components;
using Content.Server.Power.Components;
using Content.Server.Power.SMES;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Server._Mini.TypanWar;

public sealed class SectorDeflectorPowerSystem : EntitySystem
{
    public const float PowerDraw = 15000f;

    [Dependency] private readonly SharedBatterySystem _battery = default!;

    private float _elapsed;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < 1f)
            return;

        var elapsed = _elapsed;
        _elapsed = 0f;
        var shields = EntityQueryEnumerator<SectorDeflectorComponent>();
        while (shields.MoveNext(out var grid, out var shield))
        {
            if (shield.ShuttleTier > 0)
                RegenShuttle(grid, shield, elapsed);
            else
                Refresh(grid, shield, PowerDraw * elapsed);
        }
    }

    private bool HasGenerator(EntityUid grid)
    {
        var generators = EntityQueryEnumerator<DeflectorGeneratorComponent, TransformComponent>();
        while (generators.MoveNext(out _, out var generator, out var transform))
        {
            if (transform.GridUid == grid && transform.Anchored && generator.Enabled)
                return true;
        }

        return false;
    }

    public bool TryPower(EntityUid grid, SectorDeflectorComponent shield)
    {
        Refresh(grid, shield, 0f);
        return shield.Powered;
    }

    /// <summary>
    /// Spends shield energy on an interception. Station shields keep their continuous draw,
    /// shuttle shields pay per hit from grid batteries and then from the built-in buffer.
    /// </summary>
    public bool TryConsume(EntityUid grid, SectorDeflectorComponent shield, float energy)
    {
        Refresh(grid, shield, 0f);
        if (!shield.Powered)
            return false;

        if (shield.ShuttleTier <= 0)
            return true;

        if (shield.Charge < energy)
            return false;

        var left = energy;
        var batteries = EntityQueryEnumerator<BatteryComponent, TransformComponent>();
        while (batteries.MoveNext(out var uid, out var battery, out var transform))
        {
            if (left <= 0f)
                break;
            if (transform.GridUid != grid || !transform.Anchored)
                continue;
            if (_battery.GetCharge((uid, battery)) <= 0f)
                continue;
            left += _battery.ChangeCharge((uid, battery), -left);
        }

        if (left > 0f)
            shield.BufferCharge = MathF.Max(0f, shield.BufferCharge - left);

        Refresh(grid, shield, 0f);
        return true;
    }

    /// <summary>
    /// Absorbs a grid collision on a shielded grid so neither hull tiles nor crew take damage.
    /// Station shields stop collisions for free while powered; shuttle shields pay per impact.
    /// </summary>
    public bool TryAbsorbImpact(EntityUid grid, float impactEnergy)
    {
        if (impactEnergy <= 0f || !TryComp<SectorDeflectorComponent>(grid, out var shield))
            return false;

        if (shield.ShuttleTier <= 0)
            return TryConsume(grid, shield, 0f);

        var cost = Math.Clamp(impactEnergy * SectorDeflectorComponent.ShuttleCollisionCostFactor,
            SectorDeflectorComponent.ShuttleCollisionMinCost, SectorDeflectorComponent.ShuttleCollisionMaxCost);
        return TryConsume(grid, shield, cost);
    }

    private void RegenShuttle(EntityUid grid, SectorDeflectorComponent shield, float elapsed)
    {
        EnsureShuttleBuffer(shield);
        shield.BufferCharge = MathF.Min(shield.BufferCapacity,
            shield.BufferCharge + SectorDeflectorComponent.ShuttleShieldRegen * elapsed);
        Refresh(grid, shield, 0f);
    }

    private static void EnsureShuttleBuffer(SectorDeflectorComponent shield)
    {
        if (shield.BufferCapacity > 0f)
            return;
        shield.BufferCapacity = SectorDeflectorComponent.ShuttleShieldCapacity;
        shield.BufferCharge = shield.BufferCapacity;
    }

    private void Refresh(EntityUid grid, SectorDeflectorComponent shield, float remaining)
    {
        shield.Charge = 0f;
        shield.Capacity = 0f;
        shield.SmesCount = 0;

        // Integral shuttle shields live on grid batteries plus a regenerating internal buffer.
        if (shield.ShuttleTier > 0)
        {
            EnsureShuttleBuffer(shield);
            var batteryCharge = 0f;
            var batteryCapacity = 0f;
            var batteries = EntityQueryEnumerator<BatteryComponent, TransformComponent>();
            while (batteries.MoveNext(out var uid, out var battery, out var transform))
            {
                if (transform.GridUid != grid || !transform.Anchored)
                    continue;
                batteryCharge += _battery.GetCharge((uid, battery));
                batteryCapacity += battery.MaxCharge;
                shield.SmesCount++;
            }

            shield.Charge = batteryCharge + shield.BufferCharge;
            shield.Capacity = batteryCapacity + shield.BufferCapacity;
            shield.Powered = batteryCharge > 0f ||
                shield.BufferCharge >= SectorDeflectorComponent.ShuttleActivationCharge;
            return;
        }

        // Other outposts have no mapped generator and retain their independent supply.
        if ((!shield.Outpost || HasComp<AdventurerOutpostComponent>(grid)) && !HasGenerator(grid))
        {
            shield.Powered = false;
            return;
        }

        var smes = EntityQueryEnumerator<SmesComponent, BatteryComponent, PowerNetworkBatteryComponent, TransformComponent>();
        while (smes.MoveNext(out var uid, out _, out var battery, out var network, out var transform))
        {
            if (transform.GridUid != grid || !transform.Anchored || !network.Enabled || !network.CanDischarge || network.MaxSupply <= 0f)
                continue;

            // Outpost shields stay powered by their grid and never drain SMES.
            if (remaining > 0f && !shield.Outpost)
                remaining += _battery.ChangeCharge((uid, battery), -remaining);
            shield.Charge += _battery.GetCharge((uid, battery));
            shield.Capacity += battery.MaxCharge;
            shield.SmesCount++;
        }

        shield.Powered = shield.Outpost || shield.Charge > 0f;
    }
}
