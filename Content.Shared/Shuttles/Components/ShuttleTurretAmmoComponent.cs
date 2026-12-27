// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// A consumable ship turret ammunition item. Using it on the matching turret refills that
/// turret's ammunition, battery or material supply.
/// </summary>
[RegisterComponent]
public sealed partial class ShuttleTurretAmmoComponent : Component
{
    /// <summary>
    /// Base prototype ID of the turret this ammo fits, for example MiniShuttleMachineGun.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Turret;

    /// <summary>
    /// Material units added to material-fed turrets. Ignored by ammo and battery turrets,
    /// which are refilled to capacity.
    /// </summary>
    [DataField]
    public int MaterialAmount = 1000;

    /// <summary>
    /// Cartridge installed when a magazine-fed turret has an empty magazine slot.
    /// </summary>
    [DataField]
    public EntProtoId? Magazine;

    /// <summary>
    /// Rounds left in an extracted basic ammo item. Null means a full supply.
    /// </summary>
    [DataField]
    public int? AmmoCount;
}
