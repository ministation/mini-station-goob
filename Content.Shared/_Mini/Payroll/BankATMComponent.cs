// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Shared._Mini.Payroll;

/// <summary>
/// Marker of a public bank terminal. Account data is never stored on the terminal.
/// </summary>
[RegisterComponent]
public sealed partial class BankATMComponent : Component
{
}

[Serializable, NetSerializable]
public enum BankATMUiKey : byte
{
    Key,
}
