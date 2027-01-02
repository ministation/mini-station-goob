// SPDX-License-Identifier: LicenseRef-tgstation-1.0

namespace Content.Shared._Lavaland.Chasm;

[ByRefEvent]
public record struct BeforeChasmFallingEvent(EntityUid Entity, bool Cancelled = false);