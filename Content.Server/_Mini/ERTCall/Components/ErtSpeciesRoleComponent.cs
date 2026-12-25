// SPDX-License-Identifier: AGPL-3.0-or-later


using Content.Server._Mini.ERT;

namespace Content.Server._Mini.ERTCall;

[RegisterComponent, Access(typeof(ErtResponceSystem))]
public sealed partial class ErtSpeciesRoleComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public WaitingSpeciesSettings? Settings;
}
