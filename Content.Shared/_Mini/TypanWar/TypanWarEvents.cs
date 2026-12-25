// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Raised on the server when station war combat begins.
/// </summary>
public sealed class TypanWarStartedEvent : EntityEventArgs
{
    public EntityUid Rule;
    public EntityUid NtStation;
    public EntityUid TypanStation;

    public TypanWarStartedEvent(EntityUid rule, EntityUid ntStation, EntityUid typanStation)
    {
        Rule = rule;
        NtStation = ntStation;
        TypanStation = typanStation;
    }
}
