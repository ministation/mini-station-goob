// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared._Mini.TypanWar;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

public sealed class SectorDeflectorConsoleSystem : EntitySystem
{
    [Dependency] private readonly SectorDeflectorPowerSystem _power = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private float _elapsed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DeflectorConsoleComponent, AfterActivatableUIOpenEvent>(OnUiOpen);
    }

    private void OnUiOpen(EntityUid uid, DeflectorConsoleComponent component, AfterActivatableUIOpenEvent args)
    {
        UpdateState(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < 1f)
            return;

        _elapsed = 0f;
        var query = EntityQueryEnumerator<DeflectorConsoleComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_ui.IsUiOpen(uid, SectorDeflectorConsoleUiKey.Key))
                UpdateState(uid);
        }
    }

    private void UpdateState(EntityUid uid)
    {
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid || !TryComp<SectorDeflectorComponent>(grid, out var shield))
            return;

        _power.TryPower(grid, shield);
        var lastHitAge = shield.Hits > 0 ? (float) (_timing.CurTime - shield.LastHit).TotalSeconds : -1f;
        var recoveryRemaining = SectorDeflectorPowerSystem.GetRecoveryRemaining(shield, _timing.CurTime);
        var state = new SectorDeflectorConsoleState(
            shield.Powered, shield.Charge, shield.Capacity, shield.SmesCount,
            shield.Radius, shield.Hits, shield.Typan, lastHitAge, SectorDeflectorPowerSystem.PowerDraw, shield.Pirate,
            shield.IsActive, shield.Health, shield.MaxHealth, shield.RecoveryTime, recoveryRemaining);
        _ui.SetUiState(uid, SectorDeflectorConsoleUiKey.Key, state);
    }
}
