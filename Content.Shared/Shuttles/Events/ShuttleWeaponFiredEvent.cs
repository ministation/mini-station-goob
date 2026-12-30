// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Events;

[Serializable, NetSerializable]
public sealed class ShuttleWeaponFiredEvent(NetEntity gun) : EntityEventArgs
{
    public readonly NetEntity Gun = gun;
}
