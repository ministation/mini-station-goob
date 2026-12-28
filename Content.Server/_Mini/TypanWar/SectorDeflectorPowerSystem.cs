// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Spawners.Components;
using Content.Server.Power.Components;
using Content.Server.Power.SMES;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

public sealed class SectorDeflectorPowerSystem : EntitySystem
{
    public const float PowerDraw = 5000f;

    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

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
            {
                RegenShuttle(grid, shield, elapsed);
                RegenHealth(shield, elapsed);
            }
            else
            {
                Refresh(grid, shield, PowerDraw * elapsed);
                RegenHealth(shield, elapsed);
            }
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
        if (!shield.IsActive)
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
    /// Intercepts a threat if the shield has power and durability left, spending both HP and energy.
    /// Stations pay for interceptions with HP only; shuttles also drain grid batteries and their buffer.
    /// </summary>
    public bool TryIntercept(EntityUid grid, SectorDeflectorComponent shield, float hpDamage)
    {
        Refresh(grid, shield, 0f);
        if (!shield.IsActive)
            return false;

        if (shield.ShuttleTier > 0 &&
            !TryConsume(grid, shield, hpDamage * SectorDeflectorComponent.ShuttleEnergyPerHp))
            return false;

        if (hpDamage > 0f)
        {
            shield.Health = MathF.Max(0f, shield.Health - hpDamage);
            shield.LastDamage = _timing.CurTime;
            if (shield.Health <= 0f && !shield.Broken)
            {
                shield.Broken = true;
                shield.RecoveryEnd = _timing.CurTime + TimeSpan.FromSeconds(MathF.Max(0f, shield.RecoveryTime));
            }
        }

        return true;
    }

    public static float GetRecoveryRemaining(SectorDeflectorComponent shield, TimeSpan now)
    {
        if (shield.Broken)
            return MathF.Max(0f, (float) (shield.RecoveryEnd - now).TotalSeconds);

        if (shield.MaxHealth <= 0f || shield.Health >= shield.MaxHealth)
            return 0f;

        var rate = shield.MaxHealth / MathF.Max(1f, shield.RecoveryTime);
        var remaining = (shield.MaxHealth - shield.Health) / rate;
        if (shield.Powered)
        {
            var since = now - shield.LastDamage;
            var delay = TimeSpan.FromSeconds(SectorDeflectorComponent.ShieldRecoveryDelay);
            if (since < delay)
                remaining += (float) (delay - since).TotalSeconds;
        }

        return remaining;
    }

    /// <summary>
    /// Absorbs a grid collision on a shielded grid so neither hull tiles nor crew take damage.
    /// Station shields stop collisions for free while active; shuttle shields spend HP and energy.
    /// </summary>
    public bool TryAbsorbImpact(EntityUid grid, float impactEnergy)
    {
        if (impactEnergy <= 0f || !TryComp<SectorDeflectorComponent>(grid, out var shield))
            return false;

        if (shield.ShuttleTier <= 0)
            return TryIntercept(grid, shield, 0f);

        var hpDamage = Math.Clamp(impactEnergy * SectorDeflectorComponent.ShuttleCollisionHpFactor,
            SectorDeflectorComponent.ShuttleCollisionMinHp, SectorDeflectorComponent.ShuttleCollisionMaxHp);
        return TryIntercept(grid, shield, hpDamage);
    }

    private void RegenShuttle(EntityUid grid, SectorDeflectorComponent shield, float elapsed)
    {
        EnsureShuttleBuffer(shield);
        var regen = shield.ShuttleTier >= 2
            ? SectorDeflectorComponent.HeavyShieldRegen
            : SectorDeflectorComponent.ShuttleShieldRegen;
        shield.BufferCharge = MathF.Min(shield.BufferCapacity,
            shield.BufferCharge + regen * elapsed);
        Refresh(grid, shield, 0f);
    }

    private void RegenHealth(SectorDeflectorComponent shield, float elapsed)
    {
        if (shield.Broken)
        {
            if (_timing.CurTime >= shield.RecoveryEnd)
            {
                shield.Broken = false;
                shield.Health = shield.MaxHealth;
            }
            return;
        }

        if (!shield.Powered || shield.Health >= shield.MaxHealth)
            return;

        if (_timing.CurTime - shield.LastDamage < TimeSpan.FromSeconds(SectorDeflectorComponent.ShieldRecoveryDelay))
            return;

        var rate = shield.MaxHealth / MathF.Max(1f, shield.RecoveryTime);
        shield.Health = MathF.Min(shield.MaxHealth, shield.Health + rate * elapsed);
    }

    private static void EnsureShuttleBuffer(SectorDeflectorComponent shield)
    {
        if (shield.BufferCapacity > 0f)
            return;
        shield.BufferCapacity = shield.ShuttleTier >= 2
            ? SectorDeflectorComponent.HeavyShieldCapacity
            : SectorDeflectorComponent.ShuttleShieldCapacity;
        shield.BufferCharge = shield.BufferCapacity;
    }

    private void Refresh(EntityUid grid, SectorDeflectorComponent shield, float remaining)
    {
        EnsureHealth(grid, shield);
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

    private void EnsureHealth(EntityUid grid, SectorDeflectorComponent shield)
    {
        var width = 0f;
        var height = 0f;
        if (TryComp<MapGridComponent>(grid, out var mapGrid))
        {
            width = mapGrid.LocalAABB.Width;
            height = mapGrid.LocalAABB.Height;
        }

        var max = SectorDeflectorComponent.ComputeMaxHealth(width, height, shield.ShuttleTier);
        if (shield.RecoveryTime <= 0f)
            shield.RecoveryTime = shield.ShuttleTier > 0
                ? SectorDeflectorComponent.ShuttleShieldRecoveryTime
                : SectorDeflectorComponent.StationShieldRecoveryTime;

        if (shield.MaxHealth <= 0f)
        {
            shield.MaxHealth = max;
            shield.Health = max;
            return;
        }

        if (MathF.Abs(shield.MaxHealth - max) > 0.5f)
        {
            var ratio = Math.Clamp(shield.Health / shield.MaxHealth, 0f, 1f);
            shield.MaxHealth = max;
            shield.Health = ratio * max;
        }
    }
}
