// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Materials;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Weapons.Ranged.Components;

/// <summary>
/// Fires by consuming a material from the entity's <see cref="MaterialStorageComponent"/>.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MaterialAmmoProviderComponent : AmmoProviderComponent
{
    [DataField(required: true)]
    public EntProtoId Proto;

    [DataField]
    public ProtoId<MaterialPrototype> Material = "Plasma";

    [DataField]
    public int FireCost = 20;
}
