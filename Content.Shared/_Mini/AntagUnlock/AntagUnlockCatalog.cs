// SPDX-FileCopyrightText: 2026 Casha
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.AntagUnlock;

/// <summary>Legacy DB prefix kept so previously purchased antag unlocks still load.</summary>
public static class AntagUnlockCatalog
{
    public const string EntryPrefix = "antag-unlock:";

    public static string GetEntryId(string antagId) => $"{EntryPrefix}{antagId}";
}
