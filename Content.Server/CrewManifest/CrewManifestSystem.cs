// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Administration;
using Content.Server.EUI;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Server.StationRecords;
using Content.Server.StationRecords.Systems;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.CrewManifest;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Content.Shared.StationRecords;
using Robust.Shared.Configuration;
using Robust.Shared.Console;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.CrewManifest;

public sealed class CrewManifestSystem : EntitySystem
{
    [Dependency] private readonly StationSystem _stationSystem = default!;
    [Dependency] private readonly StationRecordsSystem _recordsSystem = default!;
    [Dependency] private readonly EuiManager _euiManager = default!;
    [Dependency] private readonly IConfigurationManager _configManager = default!;
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;

    /// <summary>
    ///     Cached crew manifest entries. The alternative is to outright
    ///     rebuild the crew manifest every time the state is requested:
    ///     this is inefficient.
    /// </summary>
    private readonly Dictionary<EntityUid, CrewManifestEntries> _cachedEntries = new();

    private readonly Dictionary<EntityUid, Dictionary<ICommonSession, CrewManifestEui>> _openEuis = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<AfterGeneralRecordCreatedEvent>(AfterGeneralRecordCreated);
        SubscribeLocalEvent<RecordModifiedEvent>(OnRecordModified);
        SubscribeLocalEvent<RecordRemovedEvent>(OnRecordRemoved);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeNetworkEvent<RequestCrewManifestMessage>(OnRequestCrewManifest);
        // StationJobsSystem already owns the ComponentShutdown subscription for outposts.
        SubscribeLocalEvent<LateJoinOutpostComponent, ComponentRemove>(OnOutpostRemoved);

        SubscribeLocalEvent<CrewManifestViewerComponent, BoundUIClosedEvent>(OnBoundUiClose);
        SubscribeLocalEvent<CrewManifestViewerComponent, CrewManifestOpenUiMessage>(OpenEuiFromBui);
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        foreach (var (_, euis) in _openEuis)
        {
            foreach (var (_, eui) in euis)
            {
                eui.Close();
            }
        }

        _openEuis.Clear();
        _cachedEntries.Clear();
    }

    private void OnRequestCrewManifest(RequestCrewManifestMessage message, EntitySessionEventArgs args)
    {
        if (args.SenderSession is not { } sessionCast
            || !_configManager.GetCVar(CCVars.CrewManifestWithoutEntity))
        {
            return;
        }

        if (ResolveManifestOwner(GetEntity(message.Id)) is { } owner)
            OpenEui(owner, sessionCast);
    }

    // Not a big fan of this one. Rebuilds the crew manifest every time
    // somebody spawns in, meaning that at round start, it rebuilds the crew manifest
    // wrt the amount of players readied up.
    private void AfterGeneralRecordCreated(AfterGeneralRecordCreatedEvent ev)
    {
        RefreshManifestOwners(ev.Key, ev.Origin);
    }

    private void OnRecordModified(RecordModifiedEvent ev)
    {
        RefreshManifestOwners(ev.Key, ev.Origin);
    }

    private void OnRecordRemoved(RecordRemovedEvent ev)
    {
        RefreshManifestOwners(ev.Key, ev.Origin);
    }

    private void RefreshManifestOwners(StationRecordKey key, EntityUid origin)
    {
        if (IsLiveOwner(origin))
        {
            BuildCrewManifest(origin);
            UpdateEuis(origin);
        }

        // The station's own manifest also changes when a record moves between the station and an outpost.
        if (origin != key.OriginStation && IsLiveOwner(key.OriginStation))
        {
            BuildCrewManifest(key.OriginStation);
            UpdateEuis(key.OriginStation);
        }
    }

    private void OnOutpostRemoved(EntityUid uid, LateJoinOutpostComponent component, ref ComponentRemove args)
    {
        _cachedEntries.Remove(uid);

        // Records of a removed outpost fall back to the station, so the station cache is now stale.
        if (TryComp<StationMemberComponent>(uid, out var member) && IsLiveOwner(member.Station))
        {
            _cachedEntries.Remove(member.Station);
            UpdateEuis(member.Station);
        }
    }

    private void OnBoundUiClose(EntityUid uid, CrewManifestViewerComponent component, BoundUIClosedEvent ev)
    {
        if (!Equals(ev.UiKey, component.OwnerKey))
            return;

        var owner = ResolveManifestOwner(uid);
        if (owner == null || !TryComp(ev.Actor, out ActorComponent? actorComp))
        {
            return;
        }

        CloseEui(owner.Value, actorComp.PlayerSession, uid);
    }

    /// <summary>
    ///     Resolves whose crew manifest an entity views: its late-join outpost grid if it is on one,
    ///     otherwise the station that owns it.
    /// </summary>
    public EntityUid? ResolveManifestOwner(EntityUid entity)
    {
        if (HasComp<LateJoinOutpostComponent>(entity))
            return entity;

        if (TryComp<TransformComponent>(entity, out var xform) &&
            xform.GridUid is { } grid &&
            HasComp<LateJoinOutpostComponent>(grid))
        {
            return grid;
        }

        return _stationSystem.GetOwningStation(entity);
    }

    /// <summary>
    ///     Gets the crew manifest for a given station or late-join outpost, along with its name.
    /// </summary>
    /// <param name="owner">Entity uid of the station or the late-join outpost grid.</param>
    /// <returns>The name and crew manifest entries (unordered) of the station or outpost.</returns>
    public (string name, CrewManifestEntries? entries) GetCrewManifest(EntityUid owner)
    {
        if (!IsManifestOwner(owner))
            return (string.Empty, null);

        if (!_cachedEntries.TryGetValue(owner, out var manifest))
        {
            // Stations and outposts with no crew still show their own (empty) manifest.
            BuildCrewManifest(owner);
            if (!_cachedEntries.TryGetValue(owner, out manifest))
                return (string.Empty, null);
        }

        return (GetManifestName(owner), manifest);
    }

    private string GetManifestName(EntityUid owner)
    {
        if (TryComp<LateJoinOutpostComponent>(owner, out var outpost) && !string.IsNullOrWhiteSpace(outpost.Name))
            return Loc.GetString(outpost.Name);

        return MetaData(owner).EntityName;
    }

    private bool IsManifestOwner(EntityUid owner)
    {
        return HasComp<StationRecordsComponent>(owner) || HasComp<LateJoinOutpostComponent>(owner);
    }

    private bool IsLiveOwner(EntityUid owner)
    {
        return Exists(owner) && !TerminatingOrDeleted(owner);
    }

    private void UpdateEuis(EntityUid owner)
    {
        if (!IsLiveOwner(owner))
            return;

        if (_openEuis.TryGetValue(owner, out var euis))
        {
            foreach (var eui in euis.Values)
            {
                eui.StateDirty();
            }
        }
    }

    private void OpenEuiFromBui(EntityUid uid, CrewManifestViewerComponent component, CrewManifestOpenUiMessage msg)
    {
        if (!msg.UiKey.Equals(component.OwnerKey))
        {
            Log.Error(
                "{User} tried to open crew manifest from wrong UI: {Key}. Correct owned is {ExpectedKey}",
                msg.Actor, msg.UiKey, component.OwnerKey);
            return;
        }

        var owner = ResolveManifestOwner(uid);
        if (owner == null || !TryComp(msg.Actor, out ActorComponent? actorComp))
        {
            return;
        }

        if (!_configManager.GetCVar(CCVars.CrewManifestUnsecure) && component.Unsecure)
        {
            return;
        }

        OpenEui(owner.Value, actorComp.PlayerSession, uid);
    }

    /// <summary>
    ///     Opens a crew manifest EUI for a given player.
    /// </summary>
    /// <param name="manifestOwner">Station or late-join outpost grid that we're displaying the crew manifest for.</param>
    /// <param name="session">The player's session.</param>
    /// <param name="owner">If this EUI should be 'owned' by an entity.</param>
    public void OpenEui(EntityUid manifestOwner, ICommonSession session, EntityUid? owner = null)
    {
        if (!IsManifestOwner(manifestOwner))
        {
            return;
        }

        if (!_openEuis.TryGetValue(manifestOwner, out var euis))
        {
            euis = new();
            _openEuis.Add(manifestOwner, euis);
        }

        if (euis.ContainsKey(session))
        {
            return;
        }

        var eui = new CrewManifestEui(manifestOwner, owner, this);
        euis.Add(session, eui);

        _euiManager.OpenEui(eui, session);
        eui.StateDirty();
    }

    /// <summary>
    ///     Closes an EUI for a given player.
    /// </summary>
    /// <param name="manifestOwner">Station or late-join outpost grid that we're displaying the crew manifest for.</param>
    /// <param name="session">The player's session.</param>
    /// <param name="owner">The owner of this EUI, if there was one.</param>
    public void CloseEui(EntityUid manifestOwner, ICommonSession session, EntityUid? owner = null)
    {
        if (!IsManifestOwner(manifestOwner))
        {
            return;
        }

        if (!_openEuis.TryGetValue(manifestOwner, out var euis)
            || !euis.TryGetValue(session, out var eui))
        {
            return;
        }

        if (eui.Owner == owner)
        {
            euis.Remove(session);
            eui.Close();
        }

        if (euis.Count == 0)
        {
            _openEuis.Remove(manifestOwner);
        }
    }

    /// <summary>
    ///     Builds the crew manifest for a station or late-join outpost. Stores it in the cache afterwards.
    /// </summary>
    private void BuildCrewManifest(EntityUid owner)
    {
        var entries = new CrewManifestEntries();
        if (!IsLiveOwner(owner))
        {
            _cachedEntries.Remove(owner);
            return;
        }

        var recordsStation = HasComp<StationRecordsComponent>(owner)
            ? owner
            : _stationSystem.GetOwningStation(owner);

        if (recordsStation is not { } station)
        {
            _cachedEntries[owner] = entries;
            return;
        }

        var iter = _recordsSystem.GetRecordsOfType<GeneralStationRecord>(station);

        var entriesSort = new List<(JobPrototype? job, CrewManifestEntry entry)>();
        foreach (var recordObject in iter)
        {
            var recordKey = new StationRecordKey(recordObject.Item1, station);
            if (_recordsSystem.GetRecordOrigin(recordKey) != owner)
                continue;

            var record = recordObject.Item2;
            var entry = new CrewManifestEntry(record.Name, record.JobTitle, record.JobIcon, record.JobPrototype);

            _prototypeManager.TryIndex(record.JobPrototype, out JobPrototype? job);
            entriesSort.Add((job, entry));
        }

        entriesSort.Sort((a, b) =>
        {
            var cmp = JobUIComparer.Instance.Compare(a.job, b.job);
            if (cmp != 0)
                return cmp;

            return string.Compare(a.entry.Name, b.entry.Name, StringComparison.CurrentCultureIgnoreCase);
        });

        entries.Entries = entriesSort.Select(x => x.entry).ToArray();
        _cachedEntries[owner] = entries;
    }
}

[AdminCommand(AdminFlags.Admin)]
public sealed class CrewManifestCommand : LocalizedEntityCommands
{
    [Dependency] private readonly CrewManifestSystem _manifestSystem = default!;

    public override string Command => "crewmanifest";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 1)
        {
            shell.WriteLine(Loc.GetString($"shell-need-exactly-one-argument"));
            return;
        }

        if (!NetEntity.TryParse(args[0], out var uidNet) || !EntityManager.TryGetEntity(uidNet, out var uid))
        {
            shell.WriteLine(Loc.GetString($"shell-argument-station-id-invalid", ("index", args[0])));
            return;
        }

        if (shell.Player is not { } session)
        {
            shell.WriteLine(Loc.GetString($"shell-cannot-run-command-from-server"));
            return;
        }

        _manifestSystem.OpenEui(uid.Value, session);
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length != 1)
            return CompletionResult.Empty;

        var stations = new List<CompletionOption>();
        var query = EntityManager.EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var meta = EntityManager.GetComponent<MetaDataComponent>(uid);
            stations.Add(new CompletionOption(uid.ToString(), meta.EntityName));
        }

        return CompletionResult.FromHintOptions(stations, null);
    }
}
