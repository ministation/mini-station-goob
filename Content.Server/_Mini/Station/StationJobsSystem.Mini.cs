// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server.Station.Components;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server.Station.Systems;

// Mini addition. Partial so the core StationJobsSystem keeps its Access(typeof(StationJobsSystem)) friends.
public sealed partial class StationJobsSystem
{
    /// <summary>
    /// Sets both the round-start and mid-round slot counts for a job on a station.
    /// </summary>
    public bool TrySetJobSlots(EntityUid station, ProtoId<JobPrototype> job, int amount, StationJobsComponent? stationJobs = null)
    {
        if (!Resolve(station, ref stationJobs))
            throw new ArgumentException("Tried to use a non-station entity as a station!", nameof(station));

        if (!stationJobs.SetupAvailableJobs.TryGetValue(job, out var slots))
            return false;

        slots[0] = amount;
        slots[1] = amount;

        return TrySetJobSlot(station, job.Id, amount, true, stationJobs);
    }

    /// <summary>
    /// Closes a job for both round start and late join, and removes it from overflow assignment.
    /// </summary>
    public bool LockJobSlots(EntityUid station, string jobId)
    {
        if (!TryComp<StationJobsComponent>(station, out var jobs) ||
            !jobs.SetupAvailableJobs.ContainsKey(jobId))
            return false;

        jobs.SetupAvailableJobs[jobId] = new[] { 0, 0 };
        TrySetJobSlot(station, jobId, 0, createSlot: true, jobs);
        if (jobs.OverflowJobs is HashSet<ProtoId<JobPrototype>> overflow)
            overflow.Remove(jobId);

        return true;
    }
}
