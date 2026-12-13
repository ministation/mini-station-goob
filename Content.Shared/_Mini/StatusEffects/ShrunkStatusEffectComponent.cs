// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
namespace Content.Shared._Mini.StatusEffects;

[RegisterComponent, NetworkedComponent]
public sealed partial class ShrunkStatusEffectComponent : Component
{
    [DataField]
    public Vector2 OriginalSize;
};
