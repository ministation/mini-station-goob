// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Components;

/// <summary>
/// An ammo silo that periodically feeds matching turret ammo items from its storage
/// into anchored shuttle turrets on the same grid while powered.
/// </summary>
[RegisterComponent]
public sealed partial class ShuttleAmmoSiloComponent : Component
{
    [DataField]
    public float RefillInterval = 1f;

    [ViewVariables]
    public TimeSpan NextRefill;
}

[Serializable, NetSerializable]
public enum ShuttleAmmoSiloUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ShuttleAmmoSiloItemEntry
{
    public NetEntity Item;
    public string Proto = string.Empty;
    public string Name = string.Empty;
    public string Detail = string.Empty;

    public ShuttleAmmoSiloItemEntry(NetEntity item, string proto, string name, string detail)
    {
        Item = item;
        Proto = proto;
        Name = name;
        Detail = detail;
    }
}

[Serializable, NetSerializable]
public sealed class ShuttleAmmoSiloBuiState : BoundUserInterfaceState
{
    public readonly List<ShuttleAmmoSiloItemEntry> Items;
    public readonly List<string> Turrets;

    public ShuttleAmmoSiloBuiState(List<ShuttleAmmoSiloItemEntry> items, List<string> turrets)
    {
        Items = items;
        Turrets = turrets;
    }
}

[Serializable, NetSerializable]
public sealed class ShuttleAmmoSiloEjectMessage : BoundUserInterfaceMessage
{
    public readonly NetEntity Item;

    public ShuttleAmmoSiloEjectMessage(NetEntity item)
    {
        Item = item;
    }
}
