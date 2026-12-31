// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Shuttles.Components;
using Content.Shared._NF.Shipyard.Components;
using Content.Shared.Examine;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;

namespace Content.Server.Shuttles.Systems;

/// <summary>
/// Keeps the shuttle speed penalty in sync with the anchored turrets and harpoon launchers on each grid.
/// Guns above the vessel limit can still be installed; the combat systems only let active guns fire.
/// </summary>
public sealed class ShuttleTurretLoadSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShuttleTurretComponent, AnchorStateChangedEvent>(OnTurretAnchorChanged);
        SubscribeLocalEvent<ShipHarpoonComponent, AnchorStateChangedEvent>(OnHarpoonAnchorChanged);
        // ShuttleTurretComponent, ComponentStartup is handled by ShuttleTurretTierSystem, which calls us back.
        SubscribeLocalEvent<ShuttleTurretComponent, ComponentShutdown>(OnTurretShutdown);
        SubscribeLocalEvent<ShipHarpoonComponent, ComponentStartup>(OnHarpoonStartup);
        SubscribeLocalEvent<ShipHarpoonComponent, ComponentShutdown>(OnHarpoonShutdown);
        SubscribeLocalEvent<VesselSizeComponent, ComponentStartup>(OnVesselSizeStartup);
        SubscribeLocalEvent<ShipHarpoonComponent, ExaminedEvent>(OnHarpoonExamined);
    }

    private void OnTurretAnchorChanged(Entity<ShuttleTurretComponent> ent, ref AnchorStateChangedEvent args)
    {
        OnGunAnchorChanged(ent.Owner, ref args);
    }

    private void OnHarpoonAnchorChanged(Entity<ShipHarpoonComponent> ent, ref AnchorStateChangedEvent args)
    {
        OnGunAnchorChanged(ent.Owner, ref args);
    }

    private void OnGunAnchorChanged(EntityUid uid, ref AnchorStateChangedEvent args)
    {
        var xform = args.Transform;
        if (xform.GridUid is not { } grid)
            return;

        RecalculatePenalty(grid);
    }

    private void OnTurretShutdown(Entity<ShuttleTurretComponent> ent, ref ComponentShutdown args)
    {
        RecalculateForEntity(ent.Owner, excludeSelf: true);
    }

    private void OnHarpoonStartup(Entity<ShipHarpoonComponent> ent, ref ComponentStartup args)
    {
        RecalculateForEntity(ent.Owner);
    }

    private void OnHarpoonShutdown(Entity<ShipHarpoonComponent> ent, ref ComponentShutdown args)
    {
        RecalculateForEntity(ent.Owner, excludeSelf: true);
    }

    private void OnVesselSizeStartup(Entity<VesselSizeComponent> ent, ref ComponentStartup args)
    {
        RecalculatePenalty(ent.Owner);
    }

    private void OnHarpoonExamined(Entity<ShipHarpoonComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || ent.Comp.SpeedPenalty <= 0f)
            return;

        args.PushMarkup(Loc.GetString("shuttle-turret-examine-speed-penalty",
            ("speed", $"{ent.Comp.SpeedPenalty:0.##}")));
    }

    public void RecalculateForEntity(EntityUid uid, bool excludeSelf = false)
    {
        if (!TryComp<TransformComponent>(uid, out var xform) || xform.GridUid is not { } grid)
            return;

        RecalculatePenalty(grid, excludeSelf ? uid : null);
    }

    /// <summary>
    /// Sums the speed penalties of all anchored turrets and harpoon launchers on a grid.
    /// </summary>
    public void RecalculatePenalty(EntityUid grid, EntityUid? excluded = null)
    {
        if (TerminatingOrDeleted(grid) || !TryComp<ShuttleComponent>(grid, out var shuttle))
            return;

        var penalty = 0f;
        var turrets = EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var uid, out var turret, out var xform))
        {
            if (uid == excluded || TerminatingOrDeleted(uid) || !xform.Anchored || xform.GridUid != grid)
                continue;

            penalty += turret.SpeedPenalty;
        }

        var harpoons = EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (harpoons.MoveNext(out var uid, out var harpoon, out var xform))
        {
            if (uid == excluded || TerminatingOrDeleted(uid) || !xform.Anchored || xform.GridUid != grid)
                continue;

            penalty += harpoon.SpeedPenalty;
        }

        shuttle.TurretSpeedPenalty = penalty;
    }
}
