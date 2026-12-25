// SPDX-FileCopyrightText: 2026 tgstation
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Ninja.Components;

/// <summary>
/// Marker for weapons that a space ninja is allowed to use (suit-integrated emitters, johyo, energy net).
/// The base ninja code forbids firing regular guns.
/// </summary>
[RegisterComponent]
public sealed partial class NinjaWeaponComponent : Component
{
}
