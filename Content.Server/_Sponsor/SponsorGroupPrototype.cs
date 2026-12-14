// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.SponsorImplementations.Shared;
using Robust.Shared.Prototypes;

namespace Content.Server._Sponsor;

[Prototype]
public sealed partial class SponsorGroupPrototype : IPrototype, ISponsorData
{
    [IdDataField] public string ID { get; set; } = default!;

    [DataField] public List<string> Prototypes { get; set;} = [];
    [DataField] public int ExtraCharSlots { get; set;}
    [DataField] public bool ServerPriorityJoin { get; set;}
}
