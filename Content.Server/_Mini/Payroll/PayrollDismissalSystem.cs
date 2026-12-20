// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Access.Systems;
using Content.Server.Station.Components;
using Content.Server.StationRecords.Systems;
using Content.Server._TT.StationHandleJob;
using Content.Shared.Access.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StationRecords;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.Payroll;

/// <summary>
/// Applies the actual effect of a Central Command dismissal: changes the mind job role,
/// the employee's station record (and through it the crew manifest) and the job access
/// on the employee's own ID card(s).
/// Command authorization, payroll accounting, target selection, notifications and
/// command logging are handled by <see cref="PayrollSystem"/>.
/// </summary>
public sealed class PayrollDismissalSystem : EntitySystem
{
    private static readonly ProtoId<JobPrototype> DismissedJob = "Passenger";

    private static readonly HashSet<string> ProtectedDepartments = new()
    {
        "CentralCommand",
        "CentComm",
        "DSO",
        "Typan",
        "Typan2",
    };

    // CentComm jobs that are not listed in a department or in TTStationHandleJob.
    private static readonly HashSet<string> ProtectedJobs = new()
    {
        "CentralCommandOfficial",
        "CentralCommandAdministrator",
        "CentralCommandOfficer",
        "CentralCommandOperator",
        "CBURNCommander",
    };

    [Dependency] private readonly SharedMindSystem _minds = default!;
    [Dependency] private readonly SharedRoleSystem _roles = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly IdCardSystem _idCards = default!;
    [Dependency] private readonly AccessSystem _access = default!;
    [Dependency] private readonly StationRecordsSystem _records = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly TTStationHandleJobSystem _handledJobs = default!;

    /// <summary>
    /// Dismisses <paramref name="employee"/> to <see cref="DismissedJob"/>.
    /// <paramref name="issuedCard"/> is the ID card issued to the employee on hire; it is updated
    /// even when it is no longer worn, as long as it still points to the employee's station record.
    /// Foreign cards and cards matched only by name are never changed.
    /// </summary>
    public bool TryDismiss(EntityUid employee, EntityUid? issuedCard = null)
    {
        if (TerminatingOrDeleted(employee) || !Exists(employee))
            return false;

        if (!_minds.TryGetMind(employee, out var mindId, out var mind))
            return false;

        if (!_jobs.MindTryGetJobId(mindId, out var jobId) || jobId is not { } currentJobId)
            return false;

        if (!_prototypes.TryIndex(currentJobId, out var currentJob))
            return false;

        if (!_prototypes.TryIndex(DismissedJob, out var dismissedJob))
            return false;

        // Non-humanoid jobs (Borg, StationAi, AshWalker) have no ID card and cannot be turned into Passenger.
        if (currentJobId.Id == dismissedJob.ID || IsProtectedJob(currentJobId) || currentJob.JobEntity != null)
            return false;

        // Standard job change: rewrites the existing job role on the mind and leaves an admin log entry.
        _roles.MindAddJobRole(mindId, mind, silent: true, dismissedJob.ID);

        // Only own cards are touched: a card is own when its station record key points to the employee's record.
        // shortcut: record and card updates need a station record linked from the issued card, the ID slot or the mob;
        // without one only the mind job role changes, upgrade if dismissal must fail without a record.
        if (TryGetOwnRecord(employee, issuedCard, out var recordKey, out var record))
        {
            UpdateRecord(recordKey, record, dismissedJob);

            if (issuedCard is { } issued && IsOwnCard(issued, recordKey))
                UpdateCard(issued, dismissedJob, recordKey);

            if (_inventory.TryGetSlotEntity(employee, "id", out var slotItem) &&
                _idCards.TryGetIdCard(slotItem.Value, out var slotCard) &&
                slotCard.Owner != issuedCard.GetValueOrDefault() &&
                IsOwnCard(slotCard.Owner, recordKey))
            {
                UpdateCard(slotCard.Owner, dismissedJob, recordKey);
            }
        }

        return true;
    }

    private bool IsProtectedJob(ProtoId<JobPrototype> jobId)
    {
        if (ProtectedJobs.Contains(jobId.Id))
            return true;

        if (_jobs.TryGetAllDepartments(jobId.Id, out var departments) &&
            departments.Any(department => ProtectedDepartments.Contains(department.ID)))
        {
            return true;
        }

        return _handledJobs.IsCentCommJob(jobId) || _handledJobs.IsTypanJob(jobId);
    }

    private bool TryGetOwnRecord(EntityUid employee, EntityUid? issuedCard,
        out StationRecordKey recordKey, out GeneralStationRecord record)
    {
        recordKey = default;
        record = null!;

        if (TryGetOwnRecordFromCard(employee, issuedCard, out recordKey, out record))
            return true;

        if (_inventory.TryGetSlotEntity(employee, "id", out var slotItem) &&
            _idCards.TryGetIdCard(slotItem.Value, out var slotCard) &&
            TryGetOwnRecordFromCard(employee, slotCard.Owner, out recordKey, out record))
        {
            return true;
        }

        if (TryComp<StationRecordKeyStorageComponent>(employee, out var storage) &&
            storage.Key is { } selfKey &&
            _records.TryGetRecord<GeneralStationRecord>(selfKey, out var selfRecord) &&
            IsOwnRecord(employee, selfRecord))
        {
            recordKey = selfKey;
            record = selfRecord;
            return true;
        }

        return false;
    }

    private bool TryGetOwnRecordFromCard(EntityUid employee, EntityUid? cardUid,
        out StationRecordKey recordKey, out GeneralStationRecord record)
    {
        recordKey = default;
        record = null!;

        if (cardUid is not { } card || TerminatingOrDeleted(card) || !Exists(card))
            return false;

        if (!TryComp<StationRecordKeyStorageComponent>(card, out var storage) ||
            storage.Key is not { } key ||
            !_records.TryGetRecord<GeneralStationRecord>(key, out var candidate) ||
            !IsOwnRecord(employee, candidate))
        {
            return false;
        }

        recordKey = key;
        record = candidate;
        return true;
    }

    private bool IsOwnRecord(EntityUid employee, GeneralStationRecord record)
    {
        var fingerprint = CompOrNull<FingerprintComponent>(employee)?.Fingerprint;
        var dna = CompOrNull<DnaComponent>(employee)?.DNA;
        var fingerprintCompared = fingerprint != null && record.Fingerprint != null;
        var dnaCompared = dna != null && record.DNA != null;

        if (fingerprintCompared && fingerprint != record.Fingerprint)
            return false;

        if (dnaCompared && dna != record.DNA)
            return false;

        if (fingerprintCompared || dnaCompared)
            return true;

        // Records or species without forensic data: compare the record itself to the mob, not the card.
        return record.Name == MetaData(employee).EntityName;
    }

    private bool IsOwnCard(EntityUid uid, StationRecordKey recordKey)
    {
        return TryComp<StationRecordKeyStorageComponent>(uid, out var storage) &&
               storage.Key is { } cardKey &&
               cardKey.Equals(recordKey);
    }

    private void UpdateRecord(StationRecordKey key, GeneralStationRecord record, JobPrototype job)
    {
        record.JobTitle = job.LocalizedName;
        record.JobIcon = job.Icon.Id;
        record.JobPrototype = job.ID;
        record.DisplayPriority = job.RealDisplayWeight;
        _records.Synchronize(key);
    }

    private void UpdateCard(EntityUid uid, JobPrototype job, StationRecordKey key)
    {
        if (!TryComp<IdCardComponent>(uid, out var card))
            return;

        _idCards.TryChangeJobTitle(uid, job.LocalizedName, card);

        if (_prototypes.TryIndex(job.Icon, out var icon))
            _idCards.TryChangeJobIcon(uid, icon, card);

        _idCards.TryChangeJobDepartment(uid, job, card);

        if (card.JobPrototype?.Id != job.ID)
        {
            card.JobPrototype = job.ID;
            Dirty(uid, card);
        }

        var extended = TryComp<StationJobsComponent>(key.OriginStation, out var stationJobs) &&
                       stationJobs.ExtendedAccess;

        _access.SetAccessToJob(uid, job, extended);
    }
}