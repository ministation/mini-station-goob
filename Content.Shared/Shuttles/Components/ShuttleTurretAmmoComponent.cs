// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// A consumable ship turret ammunition item. Using it on the matching turret refills that
/// turret's ammunition supply.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ShuttleTurretAmmoComponent : Component
{
    /// <summary>
    /// Base prototype ID of the turret this ammo fits, for example MiniShuttleMachineGun.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Turret;

    /// <summary>
    /// Units of ammo left in this item: rounds, shells or rockets.
    /// Fixed by the prototype and decreases as the item is used.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int AmmoCount;
}
