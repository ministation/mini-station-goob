// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server.Spawners.Components;
using Content.Server.Power.Components;
using Content.Server.Power.SMES;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;

namespace Content.Server._Mini.TypanWar;

public sealed class SectorDeflectorPowerSystem : EntitySystem
{
    public const float PowerDraw = 50000f;

    [Dependency] private readonly SharedBatterySystem _battery = default!;

    private float _elapsed;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < 1f)
            return;

        var shields = EntityQueryEnumerator<SectorDeflectorComponent>();
        while (shields.MoveNext(out var grid, out var shield))
            Refresh(grid, shield, PowerDraw * _elapsed);

        _elapsed = 0f;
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

    private void Refresh(EntityUid grid, SectorDeflectorComponent shield, float remaining)
    {
        shield.Charge = 0f;
        shield.Capacity = 0f;
        shield.SmesCount = 0;

        // Integral shuttle modules do not require a station generator or a SMES.
        if (shield.ShuttleTier > 0)
        {
            shield.Powered = true;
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
