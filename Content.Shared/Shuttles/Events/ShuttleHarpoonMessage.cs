// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Events;

/// <summary>
/// Pilot pressed the harpoon button in combat mode. Release = true drops all cables shot from this grid,
/// otherwise fires a ready harpoon at Target.
/// </summary>
[Serializable, NetSerializable]
public sealed class ShuttleHarpoonMessage(NetEntity? target, bool release) : BoundUserInterfaceMessage
{
    public readonly NetEntity? Target = target;
    public readonly bool Release = release;
}
