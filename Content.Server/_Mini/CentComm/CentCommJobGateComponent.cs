// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.CentComm;

/// <summary>
/// Jobs listed in <see cref="Jobs"/> only get slots on the station when more than
/// <see cref="MinPlayers"/> players are online at the moment the station is initialized.
/// </summary>
[RegisterComponent]
public sealed partial class CentCommJobGateComponent : Component
{
    [DataField]
    public List<ProtoId<JobPrototype>> Jobs = new();

    [DataField]
    public int MinPlayers = 20;
}
