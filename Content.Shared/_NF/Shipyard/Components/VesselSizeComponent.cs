// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.Shared._NF.Shipyard.Prototypes;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._NF.Shipyard.Components;

/// <summary>
/// Size of the vessel occupying a grid. Set when the vessel is launched from a shipyard;
/// kept out of stored snapshots and restored again on recall.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, UnsavedComponent]
public sealed partial class VesselSizeComponent : Component
{
    [DataField, AutoNetworkedField]
    public VesselSize Size = VesselSize.Small;
}

/// <summary>
/// Shared rules for the number of ship guns allowed on a vessel and for identifying guns.
/// </summary>
public static class ShuttleTurretLimit
{
    public static int GetLimit(VesselSize size) => size switch
    {
        VesselSize.Micro => 2,
        VesselSize.Small => 3,
        VesselSize.Medium => 5,
        VesselSize.Large => 6,
        _ => 2,
    };

    /// <summary>
    /// Returns the number of guns that may fire on this grid. Grids without a vessel size have no limit.
    /// </summary>
    public static bool TryGetGunLimit(EntityUid grid, IEntityManager entityManager, out int limit)
    {
        if (entityManager.TryGetComponent<VesselSizeComponent>(grid, out var vesselSize))
        {
            limit = GetLimit(vesselSize.Size);
            return true;
        }

        limit = int.MaxValue;
        return false;
    }

    /// <summary>
    /// The first <see cref="TryGetGunLimit"/> anchored guns on a grid are active and may fire;
    /// any extra guns stay installed but do not shoot.
    /// </summary>
    public static HashSet<EntityUid> GetActiveGuns(EntityUid grid, IEntityManager entityManager)
    {
        var guns = new List<EntityUid>();
        if (!entityManager.Deleted(grid) && !entityManager.IsQueuedForDeletion(grid))
        {
            var turrets = entityManager.EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
            while (turrets.MoveNext(out var uid, out _, out var xform))
            {
                if (IsCounted(entityManager, uid, grid, xform))
                    guns.Add(uid);
            }

            var harpoons = entityManager.EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
            while (harpoons.MoveNext(out var uid, out _, out var xform))
            {
                if (!entityManager.HasComponent<ShuttleTurretComponent>(uid) &&
                    IsCounted(entityManager, uid, grid, xform))
                    guns.Add(uid);
            }
        }

        guns.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        TryGetGunLimit(grid, entityManager, out var limit);
        var result = new HashSet<EntityUid>();
        for (var i = 0; i < guns.Count && i < limit; i++)
            result.Add(guns[i]);

        return result;
    }

    public static bool IsGunActive(EntityUid grid, EntityUid gun, IEntityManager entityManager)
    {
        return !TryGetGunLimit(grid, entityManager, out _) || GetActiveGuns(grid, entityManager).Contains(gun);
    }

    public static bool IsGunPrototype(EntityPrototype prototype, IComponentFactory components)
    {
        return prototype.TryGetComponent<ShuttleTurretComponent>(out _, components) ||
               prototype.TryGetComponent<ShipHarpoonComponent>(out _, components);
    }

    /// <summary>
    /// Counts anchored turrets and harpoon launchers on a grid, ignoring entities being deleted.
    /// </summary>
    public static int CountAnchored(EntityUid grid, IEntityManager entityManager)
    {
        if (entityManager.Deleted(grid) || entityManager.IsQueuedForDeletion(grid))
            return 0;

        var count = 0;
        var turrets = entityManager.EntityQueryEnumerator<ShuttleTurretComponent, TransformComponent>();
        while (turrets.MoveNext(out var uid, out _, out var xform))
        {
            if (IsCounted(entityManager, uid, grid, xform))
                count++;
        }

        var harpoons = entityManager.EntityQueryEnumerator<ShipHarpoonComponent, TransformComponent>();
        while (harpoons.MoveNext(out var uid, out _, out var xform))
        {
            if (!entityManager.HasComponent<ShuttleTurretComponent>(uid) && IsCounted(entityManager, uid, grid, xform))
                count++;
        }

        return count;
    }

    private static bool IsCounted(IEntityManager entityManager, EntityUid uid, EntityUid grid, TransformComponent xform)
    {
        if (!xform.Anchored || xform.GridUid != grid)
            return false;

        if (entityManager.IsQueuedForDeletion(uid) || entityManager.Deleted(uid))
            return false;

        return !entityManager.TryGetComponent<MetaDataComponent>(uid, out var meta) ||
               meta.EntityLifeStage < EntityLifeStage.Terminating;
    }
}
