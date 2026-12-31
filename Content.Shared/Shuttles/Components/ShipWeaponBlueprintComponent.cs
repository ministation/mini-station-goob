// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// A blueprint circuit board consumed by a ship weapon fabricator to produce a flatpack or a direct ammo item.
/// </summary>
[RegisterComponent]
public sealed partial class ShipWeaponBlueprintComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Flatpack;

    [DataField]
    public float FabricationTime = 10f;

    [DataField]
    public Dictionary<ProtoId<MaterialPrototype>, int> Materials = new();
}
