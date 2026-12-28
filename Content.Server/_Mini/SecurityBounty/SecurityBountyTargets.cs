// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Mini.TypanWar;
using Content.Server._NF.Pirate.Components;
using Content.Server._NF.Roles.Components;
using Content.Server.Roles;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.SecurityBounty;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Systems;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Mini.SecurityBounty;

/// <summary>
/// Faction role of a wanted character: shows the role label on the warrant card, picks
/// which bank the suspect's wealth is read from (Taipan uses telecrystals) and adds
/// a rank bonus to the reward.
/// </summary>
public enum SecurityBountyRole : byte
{
    PirateCrew,
    PirateFirstMate,
    PirateCaptain,
    TypanCrew,
    TypanOfficer,
    TypanCommander,
}

/// <summary>
/// A named warrant for a real pirate or Taipan character seen in the gray or green sector zone.
/// Deliberately carries no position or base data.
/// </summary>
public sealed record SecurityBountyTarget(
    string Id,
    EntityUid MindId,
    EntityUid Mob,
    string Name,
    LocId Role,
    SecurityBountyRole RoleKind)
{
    /// <summary>Taipan suspects keep their money in telecrystals; pirates and the station use credits.</summary>
    public bool UsesTelecrystals => RoleKind is SecurityBountyRole.TypanCrew
        or SecurityBountyRole.TypanOfficer
        or SecurityBountyRole.TypanCommander;

    /// <summary>Rank bonus to the reward: crew 0, first mate or officer +2, captain or commander +4.</summary>
    public int RoleBonus => RoleKind switch
    {
        SecurityBountyRole.PirateFirstMate or SecurityBountyRole.TypanOfficer => 2,
        SecurityBountyRole.PirateCaptain or SecurityBountyRole.TypanCommander => 4,
        _ => 0,
    };
}

public sealed partial class SecurityBountySystem : EntitySystem
{
    /// <summary>How long a character stays wanted after last being in a wanted sector zone.</summary>
    public static readonly TimeSpan WantedDuration = TimeSpan.FromMinutes(15);

    private const string WantedWarningSoundPath = "/Audio/Machines/warning_buzzer.ogg";
    private static readonly SoundPathSpecifier WantedWarningSound = new(WantedWarningSoundPath);

    /// <summary>Number of wanted warning sounds played, for tests.</summary>
    public int WantedWarningSoundCount { get; private set; }

    private const string PirateJobPrefix = "NFPirate";
    private const string PirateFactionId = "NFPirate";
    private const string TypanFactionId = "Typan";

    [Dependency] private readonly RoleSystem _bountyRoles = default!;
    [Dependency] private readonly NpcFactionSystem _bountyFactions = default!;
    [Dependency] private readonly SectorZoneSystem _zones = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;

    // Mind -> deadline until which the character stays wanted after leaving the wanted zone.
    private readonly Dictionary<EntityUid, TimeSpan> _wantedUntil = new();

    // Minds whose client currently shows an active wanted warning.
    private readonly HashSet<EntityUid> _wantedNotified = new();

    /// <summary>
    /// Current named warrants: pirate and Taipan characters with a faction role
    /// seen in the gray or green zone of a sector station or outpost. Once seen there,
    /// a character stays wanted for <see cref="WantedDuration"/> after leaving the zone.
    /// </summary>
    public List<SecurityBountyTarget> GetSecurityBountyTargets()
    {
        var now = _timing.CurTime;
        var targets = new List<SecurityBountyTarget>();
        var listed = new HashSet<EntityUid>();

        var minds = EntityQueryEnumerator<MindComponent>();
        while (minds.MoveNext(out var mindId, out var mind))
        {
            // A real character is a mind attached to a body; NPCs have no mind.
            // No session check: admin/ghost-role characters and tests also use minds.
            if (mind.OwnedEntity is not { } mob || !Exists(mob) || Deleted(mob))
                continue;

            // Only humanoids that can actually be handcuffed can be handed in, alive or dead.
            if (!HasComp<HumanoidAppearanceComponent>(mob))
                continue;
            if (!HasComp<MobStateComponent>(mob))
                continue;
            if (!HasComp<CuffableComponent>(mob) || !TryComp<HandsComponent>(mob, out var hands) || hands.Count <= 0)
                continue;

            if (!TryGetFactionRole(mindId, mind, mob, out var role))
                continue;
            if (!IsOnSectorMap(mob))
                continue;

            // Standing in the zone refreshes the timer; otherwise the previous visit keeps the warrant alive.
            var inZone = IsInWantedZone(mob);
            var wasWanted = _wantedUntil.TryGetValue(mindId, out var previousUntil) && previousUntil > now;
            if (inZone)
            {
                _wantedUntil[mindId] = now + WantedDuration;
                if (!wasWanted)
                    PlayWantedWarningSound(mind);
            }

            if (!_wantedUntil.TryGetValue(mindId, out var wantedUntil) || wantedUntil <= now)
            {
                _wantedUntil.Remove(mindId);
                continue;
            }

            var name = GetCharacterName(mob, mind);
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var id = $"{mindId.Id}:{(int) role}";
            targets.Add(new SecurityBountyTarget(id, mindId, mob, name, GetRoleLoc(role), role));
            listed.Add(mindId);
            SendWantedWarningState(mindId, mind, (float)(wantedUntil - now).TotalSeconds, paused: inZone);
        }

        // Hide the warning for characters that stopped being wanted or eligible.
        if (_wantedNotified.Count > 0)
        {
            List<EntityUid>? stale = null;
            foreach (var mindId in _wantedNotified)
            {
                if (!listed.Contains(mindId))
                    (stale ??= new List<EntityUid>()).Add(mindId);
            }

            if (stale != null)
            {
                foreach (var mindId in stale)
                {
                    if (TryComp<MindComponent>(mindId, out var staleMind))
                        SendWantedWarningState(mindId, staleMind, 0f, paused: false);
                    _wantedNotified.Remove(mindId);
                }
            }
        }

        // Ordered by name for a stable board; the role does not affect the order.
        targets.Sort(static (a, b) =>
        {
            var name = string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            return name != 0 ? name : a.MindId.Id.CompareTo(b.MindId.Id);
        });

        return targets;
    }

    /// <summary>
    /// Looks up a currently listed warrant by its stable id. Same filter as <see cref="GetSecurityBountyTargets"/>.
    /// </summary>
    public bool TryResolveSecurityBountyTarget(string id, out SecurityBountyTarget target)
    {
        foreach (var candidate in GetSecurityBountyTargets())
        {
            if (!string.Equals(candidate.Id, id, StringComparison.Ordinal))
                continue;

            target = candidate;
            return true;
        }

        target = default!;
        return false;
    }

    private bool TryGetFactionRole(EntityUid mindId, MindComponent mind, EntityUid mob, out SecurityBountyRole role)
    {
        role = default;

        string? jobId = null;
        if (_jobs.MindTryGetJobId(mindId, out var job) && job != null)
            jobId = job.Value.Id;

        if (jobId != null && jobId.StartsWith(PirateJobPrefix, StringComparison.Ordinal))
        {
            role = GetPirateRole(mindId, mind, mob, jobId);
            return true;
        }

        if (jobId != null && TypanWarJobs.IsTypan(jobId))
        {
            role = GetTypanRole(jobId);
            return true;
        }

        // No job (admin/ghost role/custom spawn): fall back to the mind role and faction.
        if (HasComp<AutoPirateCaptainComponent>(mob) ||
            HasComp<AutoPirateFirstMateComponent>(mob) ||
            HasComp<AutoPirateComponent>(mob) ||
            _bountyRoles.MindHasRole<NFPirateRoleComponent>((mindId, mind), out _) ||
            _bountyFactions.IsMember(mob, PirateFactionId))
        {
            role = GetPirateRole(mindId, mind, mob, null);
            return true;
        }

        if ((TryComp<TypanWarFactionComponent>(mob, out var faction) && faction.Side == TypanWarSide.Typan) ||
            _bountyFactions.IsMember(mob, TypanFactionId))
        {
            role = SecurityBountyRole.TypanCrew;
            return true;
        }

        return false;
    }

    private SecurityBountyRole GetPirateRole(EntityUid mindId, MindComponent mind, EntityUid mob, string? jobId)
    {
        if (jobId == "NFPirateCaptain" || HasComp<AutoPirateCaptainComponent>(mob))
            return SecurityBountyRole.PirateCaptain;

        if (jobId == "NFPirateFirstMate" || HasComp<AutoPirateFirstMateComponent>(mob))
            return SecurityBountyRole.PirateFirstMate;

        if (_bountyRoles.MindHasRole<NFPirateRoleComponent>((mindId, mind), out var pirateRole) &&
            pirateRole is { } roleEnt)
        {
            var antag = roleEnt.Comp1.AntagPrototype?.Id;
            if (antag == "NFPirateCaptain")
                return SecurityBountyRole.PirateCaptain;
            if (antag == "NFPirateFirstMate")
                return SecurityBountyRole.PirateFirstMate;
        }

        return SecurityBountyRole.PirateCrew;
    }

    private static SecurityBountyRole GetTypanRole(string jobId) => jobId switch
    {
        "TypanCommander" => SecurityBountyRole.TypanCommander,
        "TypanPatrol" or "TypanResearchDirector" or "TypanTechnicalOperationsSupervisor" => SecurityBountyRole.TypanOfficer,
        _ => SecurityBountyRole.TypanCrew,
    };

    private static LocId GetRoleLoc(SecurityBountyRole role) => role switch
    {
        SecurityBountyRole.PirateFirstMate => "security-bounty-role-pirate-first-mate",
        SecurityBountyRole.PirateCaptain => "security-bounty-role-pirate-captain",
        SecurityBountyRole.TypanCrew => "security-bounty-role-taipan",
        SecurityBountyRole.TypanOfficer => "security-bounty-role-taipan-officer",
        SecurityBountyRole.TypanCommander => "security-bounty-role-taipan-commander",
        _ => "security-bounty-role-pirate",
    };

    private string GetCharacterName(EntityUid mob, MindComponent mind)
    {
        var name = MetaData(mob).EntityName;
        return string.IsNullOrWhiteSpace(name) ? mind.CharacterName ?? string.Empty : name;
    }

    /// <summary>
    /// Gray and green zones of the sector: the space around stations and outposts where
    /// security can reach the suspect. Taipan and pirate bases are special zones and deep
    /// space is red, so neither starts a warrant on its own.
    /// </summary>
    private bool IsInWantedZone(EntityUid mob)
    {
        return _zones.GetZone(mob) is SectorZoneKind.Gray or SectorZoneKind.Green;
    }

    private void PlayWantedWarningSound(MindComponent mind)
    {
        if (mind.UserId is not { } userId || !_player.TryGetSessionById(userId, out var session))
            return;

        _audio.PlayGlobal(WantedWarningSound, session, AudioParams.Default.WithVolume(-3f));
        WantedWarningSoundCount++;
    }

    private void SendWantedWarningState(EntityUid mindId, MindComponent mind, float remainingSeconds, bool paused)
    {
        if (mind.UserId is not { } userId || !_player.TryGetSessionById(userId, out var session))
            return;

        if (remainingSeconds <= 0f)
        {
            RaiseNetworkEvent(new SecurityWantedWarningEvent(0f, false), session);
            _wantedNotified.Remove(mindId);
            return;
        }

        RaiseNetworkEvent(new SecurityWantedWarningEvent(remainingSeconds, paused), session);
        _wantedNotified.Add(mindId);
    }

    private bool IsOnSectorMap(EntityUid mob)
    {
        var mapId = Transform(mob).MapID;
        if (mapId == MapId.Nullspace)
            return false;

        // The sector map is the one holding a pirate outpost or a station/outpost side grid.
        var outposts = EntityQueryEnumerator<PirateOutpostComponent, TransformComponent>();
        while (outposts.MoveNext(out _, out _, out var outpostXform))
        {
            if (outpostXform.MapID == mapId)
                return true;
        }

        var sides = EntityQueryEnumerator<SectorStationSideComponent, TransformComponent>();
        while (sides.MoveNext(out _, out _, out var sideXform))
        {
            if (sideXform.MapID == mapId)
                return true;
        }

        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out _, out var shield, out var shieldXform))
        {
            if (shieldXform.MapID == mapId && shield.ShuttleTier == 0)
                return true;
        }

        return false;
    }
}
