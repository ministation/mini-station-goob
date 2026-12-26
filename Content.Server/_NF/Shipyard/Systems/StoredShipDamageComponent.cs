// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.FixedPoint;

namespace Content.Server._NF.Shipyard.Systems;

/// <summary>Damageable.Damage is read-only for map serialization. Store damage by local entity reference.</summary>
[RegisterComponent]
public sealed partial class StoredShipDamageComponent : Component
{
    [DataField]
    public Dictionary<EntityUid, Dictionary<string, FixedPoint2>> Damage = new();

    /// <summary>
    /// Repair estimate saved for hull tiles and structures that were destroyed before the snapshot
    /// was taken. Missing parts are not entities anymore, so they cannot carry Damageable damage.
    /// </summary>
    [DataField]
    public double StructuralDamage;

    /// <summary>How many blueprint tiles and anchored structures are missing from the snapshot.</summary>
    [DataField]
    public int MissingParts;
}
