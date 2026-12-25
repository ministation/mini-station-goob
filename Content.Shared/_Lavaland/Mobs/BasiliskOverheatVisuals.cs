// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Lavaland.Mobs;

/// <summary>
/// Appearance keys for the overheat state of a basilisk.
/// </summary>
[Serializable, NetSerializable]
public enum BasiliskOverheatVisuals : byte
{
    Overheated,
}
