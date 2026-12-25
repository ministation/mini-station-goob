// SPDX-FileCopyrightText: 2026 Casha
// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._Mini.JobUnlock;

public static class JobUnlockCatalog
{
    public const string EntryPrefix = "job-unlock:";

    public static string GetEntryId(string jobId) => $"{EntryPrefix}{jobId}";
}
