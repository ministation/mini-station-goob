// SPDX-FileCopyrightText: 2026 Egorik1
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Robust.Shared.Prototypes;
using Content.Shared.Roles;

namespace Content.Shared._Mini.TypanWar;

/// <summary>
/// Job-to-side mapping shared by the server balance filter and client late-join UI.
/// Dedicated CentComm roles are neutral and do not count toward either side.
/// </summary>
public static class TypanWarJobs
{
    private static readonly HashSet<string> NeutralJobs =
    [
        "CentralCommandOfficial",
        "CentralCommandAssistant",
        "OperatorCentcom",
        "SpecialOfficer",
        "ChiefCentcom",
        "OfficerSpecialAssignments",
        "MedicCentcom",
        "SecurityOfficerCentcom",
    ];

    public static bool IsTypan(string jobId) =>
        jobId.StartsWith("Typan", StringComparison.Ordinal);

    public static bool IsNeutral(string jobId) => NeutralJobs.Contains(jobId);

    public static TypanWarSide? GetSide(string jobId)
    {
        if (IsTypan(jobId))
            return TypanWarSide.Typan;

        if (IsNeutral(jobId))
            return null;

        return TypanWarSide.Nanotrasen;
    }

    public static bool IsTypan(ProtoId<JobPrototype> job) => IsTypan(job.Id);

    public static bool IsNeutral(ProtoId<JobPrototype> job) => IsNeutral(job.Id);

    public static TypanWarSide? GetSide(ProtoId<JobPrototype> job) => GetSide(job.Id);
}
