// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Server._Mini.TypanWar;
using Content.Server._NF.Pirate.Components;
using Content.Server._NF.Roles.Components;
using Content.Server._TT.StationHandleJob;
using Content.Server.Roles;
using Content.Server.Shuttles.Components;
using Content.Server.Spawners.Components;
using Content.Shared._Mini.TypanWar;
using Content.Shared.Cuffs.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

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
/// A named warrant for a real pirate or Taipan character seen outside their base in the sector.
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
    private const float PirateOutpostHomeRadius = 500f;
    private const string PirateJobPrefix = "NFPirate";
    private const string PirateFactionId = "NFPirate";
    private const string TypanFactionId = "Typan";

    [Dependency] private readonly RoleSystem _bountyRoles = default!;
    [Dependency] private readonly SharedTransformSystem _bountyTransform = default!;
    [Dependency] private readonly MobStateSystem _bountyMobState = default!;
    [Dependency] private readonly NpcFactionSystem _bountyFactions = default!;
    [Dependency] private readonly TTStationHandleJobSystem _bountyStationJobs = default!;

    /// <summary>
    /// Current named warrants: live pirate and Taipan characters with a faction role
    /// standing outside their own base on a sector map.
    /// </summary>
    public List<SecurityBountyTarget> GetSecurityBountyTargets()
    {
        var targets = new List<SecurityBountyTarget>();

        var minds = EntityQueryEnumerator<MindComponent>();
        while (minds.MoveNext(out var mindId, out var mind))
        {
            // A real character is a mind attached to a body; NPCs have no mind.
            // No session check: admin/ghost-role characters and tests also use minds.
            if (mind.OwnedEntity is not { } mob || !Exists(mob) || Deleted(mob))
                continue;

            // Only living humanoids that can actually be handcuffed can be handed in.
            if (!HasComp<HumanoidAppearanceComponent>(mob))
                continue;
            if (!TryComp<MobStateComponent>(mob, out var mobState) || _bountyMobState.IsDead(mob, mobState))
                continue;
            if (!HasComp<CuffableComponent>(mob) || !TryComp<HandsComponent>(mob, out var hands) || hands.Count <= 0)
                continue;

            if (!TryGetFactionRole(mindId, mind, mob, out var role))
                continue;
            if (!IsOnSectorMap(mob))
                continue;
            if (IsAtHomeBase(mob, role))
                continue;

            var name = GetCharacterName(mob, mind);
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var id = $"{mindId.Id}:{(int) role}";
            targets.Add(new SecurityBountyTarget(id, mindId, mob, name, GetRoleLoc(role), role));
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

    private bool IsAtHomeBase(EntityUid mob, SecurityBountyRole role)
    {
        var pirate = role is SecurityBountyRole.PirateCrew
            or SecurityBountyRole.PirateFirstMate
            or SecurityBountyRole.PirateCaptain;

        var mobXform = Transform(mob);
        if (mobXform.MapID == MapId.Nullspace)
            return false;

        if (mobXform.GridUid is { } mobGrid && IsHomeGrid(mobGrid, pirate))
            return true;

        // A shuttle docked inside a home shield also counts as home.
        var position = _bountyTransform.GetWorldPosition(mob);
        if (pirate)
        {
            var outposts = EntityQueryEnumerator<PirateOutpostComponent, TransformComponent>();
            while (outposts.MoveNext(out var outpostGrid, out _, out var outpostXform))
            {
                if (outpostXform.MapID == mobXform.MapID &&
                    Vector2.Distance(position, GetGridCenter(outpostGrid)) <= PirateOutpostHomeRadius)
                    return true;
            }
        }

        var shields = EntityQueryEnumerator<SectorDeflectorComponent, TransformComponent>();
        while (shields.MoveNext(out var shieldGrid, out var shield, out var shieldXform))
        {
            if (shieldXform.MapID != mobXform.MapID || shield.ShuttleTier > 0 || shield.Radius <= 0f)
                continue;

            var home = pirate
                ? shield.Pirate || IsHomeGrid(shieldGrid, true)
                : shield.Typan || IsHomeGrid(shieldGrid, false);
            if (!home)
                continue;

            var center = Vector2.Transform(shield.Center, _bountyTransform.GetWorldMatrix(shieldGrid));
            if (Vector2.Distance(position, center) <= shield.Radius)
                return true;
        }

        return false;
    }

    private bool IsHomeGrid(EntityUid grid, bool pirate)
    {
        if (pirate)
            return HasComp<PirateOutpostComponent>(grid);

        if (TryComp<SectorStationSideComponent>(grid, out var side))
            return side.Side == TypanWarSide.Typan && side.HideOnRadar;

        // The war preset moves grids without tagging their side; use Typan station ownership then.
        return TryComp<StationMemberComponent>(grid, out var member)
               && member.Station.IsValid()
               && Exists(member.Station)
               && _bountyStationJobs.IsTypanFactionStation(member.Station)
               && !HasComp<ShuttleComponent>(grid);
    }

    private Vector2 GetGridCenter(EntityUid grid)
    {
        if (TryComp<MapGridComponent>(grid, out var mapGrid))
            return _bountyTransform.GetWorldMatrix(grid).TransformBox(mapGrid.LocalAABB).Center;

        return _bountyTransform.GetWorldPosition(grid);
    }
}
