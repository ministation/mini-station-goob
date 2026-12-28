// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Mini.TypanWar;

/// <summary>
/// Marks a player shuttle grid as a pirate or Taipan vessel. Set on shipyard launch
/// for BlackMarket/Syndicate vessels and on pre-placed hostile shuttles of the Taipan map.
/// </summary>
[RegisterComponent]
public sealed partial class SectorHostileShuttleComponent : Component
{
    [DataField]
    public bool Pirate;

    [DataField]
    public bool Typan;

    public bool Hostile => Pirate || Typan;
}
