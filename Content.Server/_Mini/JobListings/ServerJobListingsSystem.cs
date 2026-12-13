// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Runtime.InteropServices;
using Content.Server.Database;
using Content.Shared.Mind;
using Content.Shared.Objectives.Components;
using Content.Shared.Random.Helpers;
using Content.Shared._Mini.JobListings;
using Content.Shared._Mini.Traitor;
using Robust.Shared.Random;

namespace Content.Server._Mini.JobListings;

public sealed partial class ServerJobListingsSystem : JobListingsSystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    /// Assign the store owner a random side job.
    /// When the traitor is assigned their uplink, the traitor's mind becomes the store's owner.
    /// This has to be server-side because too many objective event handlers are server-side.
    /// </summary>
    public bool AssignSideJob(Entity<JobListingsComponent> jobBoard, int effectiveLevel)
    {
        if (jobBoard.Comp.Mind is not { } mind)
        {
            Log.Warning($"[JobListings] {ToPrettyString(jobBoard)} has no mind, cannot assign side jobs.");
            return false;
        }

        if (!MindQuery.TryComp(mind, out var mindComp))
        {
            Log.Warning($"[JobListings] {ToPrettyString(jobBoard)} mind {ToPrettyString(mind)} has no MindComponent, cannot assign side jobs.");
            return false;
        }

        var ev = new GenerateSideJobsEvent(effectiveLevel, (mind, mindComp), new(), new());
        RaiseLocalEvent(jobBoard, ref ev);
        Log.Info($"[JobListings] Generation for {ToPrettyString(jobBoard)} at effective level {effectiveLevel} returned {ev.PrioritySideJobs.Count} priority and {ev.SideJobs.Count} normal side jobs.");
        if (ev.PrioritySideJobs.Count == 0 && ev.SideJobs.Count == 0)
            return false;

        var sideJob = _random.PickAndTake(ev.PrioritySideJobs.Count >= 1 ? ev.PrioritySideJobs : ev.SideJobs);
        Container.Insert(sideJob, jobBoard.Comp.AvailableSideJobs);

        foreach (var otherSideJob in ev.PrioritySideJobs)
        {
            Del(otherSideJob);
        }
        foreach (var otherSideJob in ev.SideJobs)
        {
            Del(otherSideJob);
        }

        return true;
    }

    /// <summary>
    /// Raise all the neccessary events to initialise the side job.
    /// </summary>
    /// <returns>Returns false if initialisation failed and the side job was deleted.</returns>
    public bool InitializeSideJob(EntityUid sideJob, Entity<MindComponent> mind, int effectiveLevel)
    {
        if (!ObjectiveQuery.TryComp(sideJob, out var objectiveComp))
        {
            Log.Info($"[JobListings] Side job {ToPrettyString(sideJob)} cancelled: no ObjectiveComponent.");
            Del(sideJob);
            return false;
        }

        var ev1 = new ObjectiveAssignedEvent(mind, mind.Comp);
        RaiseLocalEvent(sideJob, ref ev1);
        if (ev1.Cancelled)
        {
            Log.Info($"[JobListings] Side job {ToPrettyString(sideJob)} cancelled while assigning its objective.");
            Del(sideJob);
            return false;
        }

        var ev3 = new SideJobCreatedEvent(effectiveLevel);
        RaiseLocalEvent(sideJob, ref ev3);

        var hasSideJob = SideJobQuery.TryComp(sideJob, out var sideJobComp);
        if (ev3.Cancelled || !hasSideJob || sideJobComp!.Reward is null)
        {
            Log.Info($"[JobListings] Side job {ToPrettyString(sideJob)} cancelled at effective level {effectiveLevel}: cancelled={ev3.Cancelled}, hasSideJob={hasSideJob}, reward={sideJobComp?.Reward}.");
            Del(sideJob);
            return false;
        }

        var ev2 = new ObjectiveAfterAssignEvent(mind, mind.Comp, objectiveComp, MetaData(sideJob));
        RaiseLocalEvent(sideJob, ref ev2);

        // ObjectiveComponent is not networked in vanilla, so mirror the icon to the client.
        if (objectiveComp.Icon is { } icon)
        {
            sideJobComp!.Icon = icon;
            DirtyField(sideJob, sideJobComp, nameof(SideJobComponent.Icon));
        }
        else
        {
            Log.Warning($"[JobListings] Side job {ToPrettyString(sideJob)} has no icon after ObjectiveAfterAssignEvent.");
        }

        return true;
    }

    /// <summary>
    /// Assign the traitor side jobs until their available slots are filled.
    /// </summary>
    public bool FillSideJobs(Entity<JobListingsComponent> jobBoard)
    {
        var effectiveLevel = GetReputationLevel(jobBoard);
        var jobsAssignedOfCurrentLevel = 0;
        Log.Info($"[JobListings] FillSideJobs for {ToPrettyString(jobBoard)}: effective level {effectiveLevel}, {CountSideJobs(jobBoard)}/{jobBoard.Comp.MaximumSideJobs} jobs.");

        while (CountSideJobs(jobBoard) < jobBoard.Comp.MaximumSideJobs)
        {
            if (!AssignSideJob(jobBoard, effectiveLevel))
            {
                // if we are above 0 effective level, try reduce it by 1 and try again to assign
                if (effectiveLevel > 0)
                {
                    Log.Info($"[JobListings] No side jobs at effective level {effectiveLevel} for {ToPrettyString(jobBoard)}, trying level {effectiveLevel - 1}.");
                    jobsAssignedOfCurrentLevel = 0;
                    effectiveLevel -= 1;
                    continue;
                }

                Log.Warning($"[JobListings] No side jobs generated for {ToPrettyString(jobBoard)} at effective level 0. The board will remain empty.");
                return false;
            }

            // if we reached the limit then start assigning jobs of the level below
            // this is so that when we reach a new level we still get some jobs of the old level to keep things interesting
            jobsAssignedOfCurrentLevel += 1;
            if (jobsAssignedOfCurrentLevel >= jobBoard.Comp.SideJobsPerLevel && effectiveLevel > 0)
            {
                jobsAssignedOfCurrentLevel = 0;
                effectiveLevel -= 1;
            }
        }

        Log.Info($"[JobListings] FillSideJobs finished for {ToPrettyString(jobBoard)} with {CountSideJobs(jobBoard)}/{jobBoard.Comp.MaximumSideJobs} jobs.");
        return true;
    }

    public override void Refresh(Entity<JobListingsComponent> jobBoard)
    {
        base.Refresh(jobBoard);
        Log.Info($"[JobListings] Refreshing {ToPrettyString(jobBoard)}.");
        Container.CleanContainer(jobBoard.Comp.AvailableSideJobs);
        FillSideJobs(jobBoard);
        // Container insert/remove dirties ContainerManagerComponent; dirty the board too so the client
        // gets the new refresh timer/reputation/remotes together with the refreshed job list.
        Dirty(jobBoard.Owner, jobBoard.Comp);
    }

    /// <summary>
    /// Update the CachedProgress field on a sidejob.
    /// </summary>
    /// <param name="sideJob"></param>
    private void UpdateSideJob(Entity<JobListingsComponent> jobBoard, Entity<SideJobComponent> sideJob)
    {
        if (jobBoard.Comp.Mind is null)
            return;
        var mind = jobBoard.Comp.Mind;
        if (!MindQuery.TryComp(mind, out var mindComp))
            return;
        var progress = _objectives.GetProgress(sideJob.Owner, (mind.Value, mindComp));
        if (progress is null)
            return;
        sideJob.Comp.CachedProgress = progress.Value;
        DirtyField(sideJob.Owner, sideJob.Comp, nameof(SideJobComponent.CachedProgress));
    }

    protected override void UpdateAllSideJobs(Entity<JobListingsComponent> jobBoard)
    {
        foreach (var sideJob in jobBoard.Comp.AvailableSideJobs.ContainedEntities)
        {
            if (!SideJobQuery.TryComp(sideJob, out var sideJobComp))
                return;
            UpdateSideJob(jobBoard, (sideJob, sideJobComp));
        }

        foreach (var sideJob in jobBoard.Comp.AcceptedSideJobs.ContainedEntities)
        {
            if (!SideJobQuery.TryComp(sideJob, out var sideJobComp))
                return;
            UpdateSideJob(jobBoard, (sideJob, sideJobComp));
        }
    }

    /// <summary>
    /// Create a job board for a mind.
    /// The mind needs the <see cref="UplinkOwnerComponent"/> so this method knows what entities to make into remotes.
    /// </summary>
    /// <param name="mind"></param>
    /// <param name="jobBoardProto"></param>
    public void CreateJobBoard(Entity<MindComponent> mind, EntProtoId<JobListingsComponent> jobBoardProto)
    {
        // make job board
        var jobBoard = Spawn(jobBoardProto);
        PVSOverrideEntity(mind, jobBoard);
        var jobBoardComp = JobListingsQuery.Comp(jobBoard);

        // init mind
        jobBoardComp.Mind = mind.Owner;
        DirtyField(jobBoard, jobBoardComp, nameof(JobListingsComponent.Mind));
        // EnsureComp so creating a new job board (e.g. after a respawn) doesn't crash
        // if the mind already has an owner component from a previous board.
        var ownerComp = EnsureComp<JobListingsOwnerComponent>(mind);
        ownerComp.JobListings = jobBoard;
        Dirty(mind, ownerComp);

        // init job board
        FillSideJobs((jobBoard, jobBoardComp));
        SetRefreshTime((jobBoard, jobBoardComp));
        // Container inserts dirty ContainerManagerComponent, but make sure the board state itself is sent too.
        Dirty(jobBoard, jobBoardComp);

        Log.Info($"[JobListings] Created job board {ToPrettyString(jobBoard)} for {ToPrettyString(mind.Owner)} with {CountSideJobs((jobBoard, jobBoardComp))} initial jobs.");

        // link pre-existing remotes
        if (!UplinkQuery.TryComp(mind, out var uplinkComp))
            return;

        foreach (var remote in uplinkComp.Remotes)
        {
            LinkRemote((jobBoard, jobBoardComp), remote);
            var ev = new JobBoardCreatedEvent();
            RaiseLocalEvent(remote, ref ev);
        }
    }

    [SubscribeLocalEvent]
    private void OnUplinkCreated(ref UplinkCreatedEvent args)
    {
        if (Mind.GetMind(args.User) is not { } mind)
            return;

        var ownerComp = EnsureComp<UplinkOwnerComponent>(mind);
        ownerComp.Remotes.Add(args.Host);
        Dirty(mind, ownerComp);
    }

    [SubscribeLocalEvent]
    private void OnUplinkRelinked(ref UplinkRelinkedEvent args)
    {
        if (HasComp<RemoteJobListingsComponent>(args.Host)) // this can be raised multiple times for the same implant if you keep removing and reinjected it
            return;

        var uplinkComp = EnsureComp<UplinkOwnerComponent>(args.Mind);
        uplinkComp.Remotes.Add(args.Host);
        Dirty(args.Mind, uplinkComp);

        if (!OwnerQuery.TryComp(args.Mind, out var ownerComp))
            return;
        if (!JobListingsQuery.TryComp(ownerComp.JobListings, out var jobBoardComp))
            return;

        LinkRemote((ownerComp.JobListings, jobBoardComp), args.Host);
    }

    [SubscribeLocalEvent]
    private void OnCreateJobBoard(Entity<MindComponent> mind, ref CreateJobBoardEvent args)
    {
        CreateJobBoard(mind, args.JobBoardProto);
    }
}
