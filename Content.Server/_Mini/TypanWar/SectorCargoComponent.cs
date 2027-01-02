// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Marks one of the two neutral cargo containers of the sector mission.
/// </summary>
[RegisterComponent]
public sealed partial class SectorCargoComponent : Component
{
    [DataField]
    public bool Delivered;
}
