// SPDX-FileCopyrightText: 2026 cryals (Arcane)
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Antag;
using Content.Server.GameTicking;
using Content.Shared._Mini.RoundIntro;
using Content.Shared.Antag;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;

namespace Content.Server._Mini.RoundIntro;

/// <summary>
///     Presents the assigned role after spawn hooks have run, without affecting admission to the round.
/// </summary>
public sealed partial class RoundIntroSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedJobSystem _jobs = default!;

    public const int MaxColleagues = 20;

    private readonly record struct PendingIntro(
        ICommonSession Player,
        EntityUid Mob,
        EntityUid Station,
        ProtoId<JobPrototype>? JobId,
        HumanoidCharacterProfile? Profile,
        bool LateJoin);

    private readonly List<PendingIntro> _pending = new();
    private readonly HashSet<ICommonSession> _pendingSessions = new();
    private readonly HashSet<ICommonSession> _spawningPool = new();
    private readonly Dictionary<ICommonSession, SoundSpecifier> _briefingSounds = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnBeforePlayerSpawning, before: [typeof(AntagSelectionSystem)]);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete, before: [typeof(AntagSelectionSystem)]);
        SubscribeLocalEvent<AfterAntagEntitySelectedEvent>(OnAfterAntagSelected);
        SubscribeLocalEvent<AntagBriefingSoundEvent>(OnAntagBriefingSound);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ClearPending());
    }

    private void OnBeforePlayerSpawning(RulePlayerSpawningEvent ev)
    {
        if (!_cfg.GetCVar(CCVars.RoundIntro))
            return;

        foreach (var player in ev.PlayerPool)
        {
            _spawningPool.Add(player);
        }
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (ev.Silent || !_cfg.GetCVar(CCVars.RoundIntro))
            return;

        if (!_pendingSessions.Add(ev.Player))
            return;

        _pending.Add(new PendingIntro(ev.Player, ev.Mob, ev.Station, ev.JobId, ev.Profile, ev.LateJoin));
    }

    private void OnAfterAntagSelected(ref AfterAntagEntitySelectedEvent ev)
    {
        if (!_cfg.GetCVar(CCVars.RoundIntro) || ev.Session is not { } session)
            return;

        if (!_spawningPool.Contains(session) || !_pendingSessions.Add(session))
            return;

        _pending.Add(new PendingIntro(session, ev.EntityUid, EntityUid.Invalid, null, null, false));
    }

    private void OnAntagBriefingSound(ref AntagBriefingSoundEvent ev)
    {
        if (!_cfg.GetCVar(CCVars.RoundIntro))
            return;

        if (!_pendingSessions.Contains(ev.Session) && !_spawningPool.Contains(ev.Session))
            return;

        _briefingSounds.TryAdd(ev.Session, ev.Sound);
        ev.Suppressed = true;
    }

    public override void Update(float frameTime)
    {
        if (_pending.Count == 0 && _spawningPool.Count == 0 && _briefingSounds.Count == 0)
            return;

        var delivered = new HashSet<ICommonSession>();
        if (_cfg.GetCVar(CCVars.RoundIntro))
            SendIntros(delivered);

        foreach (var (session, sound) in _briefingSounds)
        {
            if (!delivered.Contains(session) && session.Status == SessionStatus.InGame)
                _audio.PlayGlobal(sound, session);
        }

        ClearPending();
    }

    private void ClearPending()
    {
        _pending.Clear();
        _pendingSessions.Clear();
        _spawningPool.Clear();
        _briefingSounds.Clear();
    }

    private void SendIntros(HashSet<ICommonSession> delivered)
    {
        var primaryDepartments = new Dictionary<ProtoId<JobPrototype>, string?>();
        var crew = new Dictionary<(EntityUid, string), List<(EntityUid, RoundIntroColleague)>>();

        foreach (var spawn in _pending)
        {
            if (spawn.LateJoin || spawn.Player.Status != SessionStatus.InGame ||
                spawn.Player.AttachedEntity != spawn.Mob || TerminatingOrDeleted(spawn.Mob) ||
                spawn.JobId is not { } job || spawn.Profile is not { } profile ||
                !IsValidStation(spawn.Station))
                continue;

            var deptId = ResolvePrimaryDepartment(job, primaryDepartments);
            if (deptId == null)
                continue;

            var key = (spawn.Station, deptId);
            if (!crew.TryGetValue(key, out var members))
                crew.Add(key, members = new());

            members.Add((spawn.Mob, new RoundIntroColleague(Name(spawn.Mob), job, BuildPublicAppearance(profile))));
        }

        foreach (var spawn in _pending)
        {
            if (spawn.Player.Status != SessionStatus.InGame ||
                spawn.Player.AttachedEntity is not { } entity || TerminatingOrDeleted(entity) ||
                !_minds.TryGetMind(spawn.Player, out var mindId, out var mind) || mind.OwnedEntity != entity)
                continue;

            var isCrewBody = entity == spawn.Mob && spawn.Profile != null;
            ProtoId<JobPrototype>? job = isCrewBody ? spawn.JobId : null;

            ProtoId<AntagPrototype>? antagonist = null;
            foreach (var role in _roles.MindGetAllRoleInfo(mindId))
            {
                if (!role.Antagonist || !_prototypes.HasIndex<AntagPrototype>(role.Prototype))
                    continue;

                antagonist = role.Prototype;
                break;
            }

            var colleagues = new List<RoundIntroColleague>(MaxColleagues);
            var extraColleagueCount = 0;
            if (!spawn.LateJoin && job is { } crewJob && IsValidStation(spawn.Station))
            {
                var deptId = ResolvePrimaryDepartment(crewJob, primaryDepartments);
                if (deptId != null && crew.TryGetValue((spawn.Station, deptId), out var members))
                {
                    var totalPeers = 0;
                    foreach (var (member, info) in members)
                    {
                        if (member == entity)
                            continue;

                        totalPeers++;
                        if (colleagues.Count < MaxColleagues)
                            colleagues.Add(info);
                    }

                    extraColleagueCount = Math.Max(0, totalPeers - colleagues.Count);
                }
            }

            var station = isCrewBody && IsValidStation(spawn.Station)
                ? Name(spawn.Station)
                : null;

            var titleLocKey = ResolveTitleLocKey(job);

            _briefingSounds.TryGetValue(spawn.Player, out var revealSound);

            RaiseNetworkEvent(new RoundIntroEvent(
                    GetNetEntity(entity),
                    Name(entity),
                    job,
                    antagonist,
                    station,
                    spawn.LateJoin,
                    revealSound,
                    colleagues.ToArray(),
                    extraColleagueCount,
                    titleLocKey),
                spawn.Player.Channel);
            delivered.Add(spawn.Player);
        }
    }

    private string ResolveTitleLocKey(ProtoId<JobPrototype>? job)
    {
        if (job is not { } jobId)
            return "mini-round-intro-crew";

        switch (jobId.Id)
        {
            case "AshWalker":
                return "mini-round-intro-ashwalker";
            case "AdventurerGuildMaster":
            case "Passenger":
                return "mini-round-intro-adventurer";
            case "Prisoner":
            case "KatorgaMiner":
            case "KatorgaFreeman":
                return "mini-round-intro-katorga";
            case "NFPirateCaptain":
            case "NFPirateFirstMate":
            case "NFPirate":
                return "mini-round-intro-pirate";
        }

        if (jobId.Id.StartsWith("Typan", StringComparison.Ordinal))
            return "mini-round-intro-typan";

        if (!_jobs.TryGetAllDepartments(jobId.Id, out var departments))
            return "mini-round-intro-crew";

        var hasCentralCommand = false;
        foreach (var department in departments)
        {
            switch (department.ID)
            {
                case "DSO":
                    return "mini-round-intro-dso";
                case "Typan":
                case "Typan2":
                    return "mini-round-intro-typan";
                case "Ashwalker":
                    return "mini-round-intro-ashwalker";
                case "CentComm":
                case "CentralCommand":
                    hasCentralCommand = true;
                    break;
            }
        }

        return hasCentralCommand ? "mini-round-intro-centcomm" : "mini-round-intro-crew";
    }

    private bool IsValidStation(EntityUid station)
    {
        return station.IsValid() && !TerminatingOrDeleted(station) && HasComp<StationDataComponent>(station);
    }

    private string? ResolvePrimaryDepartment(
        ProtoId<JobPrototype> job,
        Dictionary<ProtoId<JobPrototype>, string?> cache)
    {
        if (cache.TryGetValue(job, out var cached))
            return cached;

        if (_jobs.TryGetPrimaryDepartment(job.Id, out var primary))
        {
            cache.Add(job, primary.ID);
            return primary.ID;
        }

        _jobs.TryGetAllDepartments(job.Id, out var choices);
        DepartmentPrototype? best = null;
        foreach (var choice in choices)
        {
            if (best == null || DepartmentUIComparer.Instance.Compare(choice, best) < 0)
                best = choice;
        }

        var id = best?.ID;
        cache.Add(job, id);
        return id;
    }

    private static RoundIntroColleagueAppearance BuildPublicAppearance(HumanoidCharacterProfile profile)
    {
        return new RoundIntroColleagueAppearance(
            profile.Species,
            profile.Sex,
            profile.Appearance);
    }
}
