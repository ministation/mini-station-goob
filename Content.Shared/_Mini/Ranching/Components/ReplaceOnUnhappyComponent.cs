// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Ranching.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ReplaceOnUnhappyComponent : Component
{
    [DataField]
    public float HappinessRequired = -50f;

    [DataField(required:true)]
    public EntProtoId Ent;
}
