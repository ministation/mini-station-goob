// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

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
