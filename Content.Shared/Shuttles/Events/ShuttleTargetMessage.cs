// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;
using Robust.Shared.Map;

namespace Content.Shared.Shuttles.Events;

[Serializable, NetSerializable]
public sealed class ShuttleTargetMessage(NetEntity? target, bool fire, NetCoordinates? point = null) : BoundUserInterfaceMessage
{
    public readonly NetEntity? Target = target;
    public readonly bool Fire = fire;
    public readonly NetCoordinates? Point = point;
}

[Serializable, NetSerializable]
public enum ShuttleTargetStatus : byte
{
    Idle,
    Tracking,
    Firing,
    Lost,
    NoGuns,
    Busy,
    Unavailable,
}

[Serializable, NetSerializable]
public sealed class ShuttleTargetState(
    ShuttleTargetStatus status,
    NetEntity? target = null,
    int guns = 0,
    int harpoons = 0,
    bool harpoonTethered = false,
    NetCoordinates? point = null)
    : BoundUserInterfaceMessage
{
    public readonly ShuttleTargetStatus Status = status;
    public readonly NetEntity? Target = target;
    public readonly int Guns = guns;
    public readonly int Harpoons = harpoons;
    public readonly bool HarpoonTethered = harpoonTethered;
    public readonly NetCoordinates? Point = point;
}
