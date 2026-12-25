// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles.Components;

namespace Content.Server._NF.Roles.Components;

/// <summary>
/// Added to mind role entities to tag that they are a pirate.
/// </summary>
[RegisterComponent]
public sealed partial class NFPirateRoleComponent : BaseMindRoleComponent
{
}
