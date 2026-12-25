// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Server._Mini.ERT.Components;

/// <summary>
/// Компонент для бойцов ERT отряда.
/// При добавлении mind им будет назначен objective с целью вызова.
/// </summary>
[RegisterComponent]
public sealed partial class ErtStaffComponent : Component
{
    /// <summary>
    /// Цель вызова ERT отряда.
    /// </summary>
    [DataField]
    public string? CallReason;
}
