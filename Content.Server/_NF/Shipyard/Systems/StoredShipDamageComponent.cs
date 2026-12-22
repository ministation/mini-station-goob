// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.FixedPoint;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>Damageable.Damage is read-only for map serialization. Store damage by local entity reference.</summary>
[RegisterComponent]
public sealed partial class StoredShipDamageComponent : Component
{
    [DataField]
    public Dictionary<EntityUid, Dictionary<string, FixedPoint2>> Damage = new();
}
