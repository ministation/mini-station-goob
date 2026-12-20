// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.Payroll.Cartridges;

/// <summary>
/// Marker of the personal bank cartridge. Balances are never stored on the cartridge or PDA.
/// </summary>
[RegisterComponent]
public sealed partial class PayrollBankCartridgeComponent : Component
{
}

/// <summary>
/// Marker of the Central Command payroll management cartridge.
/// </summary>
[RegisterComponent]
public sealed partial class PayrollManagementCartridgeComponent : Component
{
}
