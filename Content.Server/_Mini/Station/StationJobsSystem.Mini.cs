// SPDX-License-Identifier: AGPL-3.0-or-later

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
    /// Returns a copy of the configured [roundStart, midRound] slots for a job, or null if absent.
    /// </summary>
    public int[]? GetJobSlotConfig(EntityUid station, string jobId)
    {
        if (!TryComp<StationJobsComponent>(station, out var jobs) ||
            !jobs.SetupAvailableJobs.TryGetValue(jobId, out var slots))
            return null;

        return new[] { slots[0], slots[1] };
    }

    /// <summary>
    /// Restores or overrides both configured and current job slots, keeping overflow flags consistent.
    /// Negative values mean unlimited slots.
    /// </summary>
    public bool SetJobSlotConfig(EntityUid station, string jobId, int roundStart, int midRound)
    {
        if (!TryComp<StationJobsComponent>(station, out var jobs) ||
            !jobs.SetupAvailableJobs.ContainsKey(jobId))
            return false;

        jobs.SetupAvailableJobs[jobId] = new[] { roundStart, midRound };
        if (midRound < 0)
            MakeJobUnlimited(station, jobId, jobs);
        else
            TrySetJobSlot(station, jobId, midRound, createSlot: true, jobs);

        if (jobs.OverflowJobs is HashSet<ProtoId<JobPrototype>> overflow)
        {
            if (roundStart < 0 && !IsOutpostOnlyJob(jobId))
                overflow.Add(jobId);
            else
                overflow.Remove(jobId);
        }

        return true;
    }
}
