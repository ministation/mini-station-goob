// SPDX-FileCopyrightText: 2026 Goob Station Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityTable.Conditions;

/// <summary>
/// Raised to ask whether a holiday is currently active. Handled on the server.
/// </summary>
[ByRefEvent]
public record struct HolidayCheckEvent(string Holiday)
{
    public bool IsHoliday;
}

/// <summary>
/// Condition that passes only if one of the listed holidays is currently active.
/// </summary>
public sealed partial class HolidayTableCondition : EntityTableCondition
{
    [DataField]
    public List<string> Holidays = [];

    protected override bool EvaluateImplementation(EntityTableSelector root,
        IEntityManager entMan,
        IPrototypeManager proto,
        EntityTableContext ctx)
    {
        foreach (var holiday in Holidays)
        {
            var ev = new HolidayCheckEvent(holiday);
            entMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            if (ev.IsHoliday)
                return true;
        }

        return false;
    }
}
