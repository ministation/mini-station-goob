// SPDX-License-Identifier: AGPL-3.0-or-later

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
