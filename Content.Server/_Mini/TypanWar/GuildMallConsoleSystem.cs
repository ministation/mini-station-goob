// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Spawners.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Access.Systems;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Timing;

namespace Content.Server._Mini.TypanWar;

public sealed class GuildMallConsoleSystem : EntitySystem
{
    [Dependency] private readonly GuildMallSystem _mall = default!;
    [Dependency] private readonly SectorDeflectorPowerSystem _power = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private float _elapsed;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GuildMallConsoleComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<GuildMallConsoleComponent, AfterActivatableUIOpenEvent>(OnUiOpened);
        Subs.BuiEvents<GuildMallConsoleComponent>(GuildMallConsoleUiKey.Key, subs =>
        {
            subs.Event<GuildMallToggleShieldMessage>(OnToggleShield);
            subs.Event<GuildMallSetLevelMessage>(OnSetLevel);
            subs.Event<GuildMallAnnounceMessage>(OnAnnounce);
        });
    }

    private bool CanUse(EntityUid user, EntityUid console)
    {
        return HasComp<GuildMallManagerComponent>(user) && _access.IsAllowed(user, console);
    }

    private void OnOpenAttempt(Entity<GuildMallConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (CanUse(args.User, ent.Owner))
            return;

        args.Cancel();
        if (!args.Silent)
            _popup.PopupEntity(Loc.GetString("guild-mall-console-denied"), ent, args.User);
    }

    private void OnUiOpened(EntityUid uid, GuildMallConsoleComponent component, AfterActivatableUIOpenEvent args)
    {
        UpdateState(uid, component);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _elapsed += frameTime;
        if (_elapsed < 1f)
            return;

        _elapsed = 0f;
        var query = EntityQueryEnumerator<GuildMallConsoleComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, GuildMallConsoleUiKey.Key))
                UpdateState(uid, comp);
        }
    }

    private void OnToggleShield(EntityUid uid, GuildMallConsoleComponent comp, GuildMallToggleShieldMessage args)
    {
        if (!CanUse(args.Actor, uid) || !TryGetOutpostGrid(uid, out var grid))
            return;

        _mall.TryToggleShield(grid);
        UpdateState(uid, comp);
    }

    private void OnSetLevel(EntityUid uid, GuildMallConsoleComponent comp, GuildMallSetLevelMessage args)
    {
        if (!CanUse(args.Actor, uid) || !TryGetOutpostGrid(uid, out var grid))
            return;

        _mall.TrySetSectorLevel(grid, args.Level);
        UpdateState(uid, comp);
    }

    private void OnAnnounce(EntityUid uid, GuildMallConsoleComponent comp, GuildMallAnnounceMessage args)
    {
        if (!CanUse(args.Actor, uid) || !TryGetOutpostGrid(uid, out var grid))
            return;

        _mall.TryAnnounce(grid, args.Template, args.Custom, comp);
        UpdateState(uid, comp);
    }

    private bool TryGetOutpostGrid(EntityUid uid, out EntityUid grid)
    {
        grid = default;
        if (Transform(uid).GridUid is not { } gridUid || !HasComp<AdventurerOutpostComponent>(gridUid))
            return false;

        grid = gridUid;
        return true;
    }

    private void UpdateState(EntityUid uid, GuildMallConsoleComponent comp)
    {
        var grid = Transform(uid).GridUid;
        var shieldEnabled = false;
        var shieldPowered = false;
        var charge = 0f;
        var capacity = 0f;
        var smesCount = 0;
        var radius = 0f;
        var shieldActive = false;
        var shieldHealth = 0f;
        var shieldMaxHealth = 0f;
        var shieldRecoveryRemaining = 0f;
        var currentLevel = string.Empty;
        var levels = new List<string>();

        if (grid is { } gridUid && HasComp<AdventurerOutpostComponent>(gridUid))
        {
            shieldEnabled = _mall.IsShieldEnabled(gridUid);
            if (TryComp<SectorDeflectorComponent>(gridUid, out var shield))
            {
                _power.TryPower(gridUid, shield);
                shieldPowered = shield.Powered;
                charge = shield.Charge;
                capacity = shield.Capacity;
                smesCount = shield.SmesCount;
                radius = shield.Radius;
                shieldActive = shield.IsActive;
                shieldHealth = shield.Health;
                shieldMaxHealth = shield.MaxHealth;
                shieldRecoveryRemaining = SectorDeflectorPowerSystem.GetRecoveryRemaining(shield, _timing.CurTime);
            }

            currentLevel = _mall.GetSectorLevel(gridUid);
            levels = _mall.GetSectorLevels(gridUid);
        }

        var cooldown = MathF.Max(0f, (float) (comp.NextAnnouncement - _timing.CurTime).TotalSeconds);
        _ui.SetUiState(uid, GuildMallConsoleUiKey.Key, new GuildMallConsoleState(
            shieldEnabled, shieldPowered, charge, capacity, smesCount, radius,
            SectorDeflectorPowerSystem.PowerDraw, currentLevel, levels, cooldown,
            shieldActive, shieldHealth, shieldMaxHealth, shieldRecoveryRemaining));
    }
}
