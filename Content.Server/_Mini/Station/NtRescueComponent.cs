// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.Station;

/// <summary>Patients still missing from this rescue site. The list expires with the grid.</summary>
[RegisterComponent]
public sealed partial class NtRescueComponent : Component
{
    [DataField(required: true)]
    public List<EntityUid> Patients = new();
}
