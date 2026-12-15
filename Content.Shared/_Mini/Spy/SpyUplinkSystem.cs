// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._Mini.Spy.Ui;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Shared._Mini.Spy;

/// <summary>
/// Shared helpers for the spy uplink. The client uses this to read the networked
/// spy rule/role state, while the server extends it with interaction logic.
/// </summary>
public sealed class SpyUplinkSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _role = default!;
    [Dependency] private SharedJobSystem _job = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpyUplinkComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<SpyRuleComponent, AfterAutoHandleStateEvent>(OnAfterAutoHandleState);
        SubscribeLocalEvent<SpyUplinkComponent, ComponentGetStateAttemptEvent>(OnStateAttempt);
    }

    private void OnMapInit(Entity<SpyUplinkComponent> ent, ref MapInitEvent args)
    {
        _ui.SetUi(ent.Owner, SpyUplinkUiKey.Key, new InterfaceData("SpyUplinkBoundUserInterface"));
    }

    private void OnAfterAutoHandleState(Entity<SpyRuleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshUi();
    }

    private void OnStateAttempt(Entity<SpyUplinkComponent> ent, ref ComponentGetStateAttemptEvent args)
    {
        args.Cancelled = !CanGetState(args.Player);
    }

    private bool CanGetState(ICommonSession? player)
    {
        if (player is null || !_mind.TryGetMind(player.UserId, out var mind))
            return true;

        return TryGetSpyRoleMind(mind.Value) != null;
    }

    public void RefreshUi()
    {
        var query = EntityQueryEnumerator<SpyUplinkComponent, UserInterfaceComponent>();
        while (query.MoveNext(out var uplink, out _, out var ui))
        {
            RefreshUi((uplink, ui));
        }
    }

    public void RefreshUi(Entity<UserInterfaceComponent?> uplink)
    {
        if (_ui.TryGetOpenUi(uplink, SpyUplinkUiKey.Key, out var bui))
            bui.Update();
    }

    public Entity<MindRoleComponent, SpyRoleComponent>? TryGetSpyRoleMind(EntityUid mind)
    {
        if (!_role.MindHasRole<SpyRoleComponent>(mind, out var role))
            return null;

        return role;
    }

    public Entity<MindRoleComponent, SpyRoleComponent>? TryGetSpyRole(EntityUid user)
    {
        if (!_mind.TryGetMind(user, out var mind, out _))
            return null;

        return TryGetSpyRoleMind(mind);
    }

    public EntityUid? TryGetSpyRule(EntityUid user)
    {
        if (TryGetSpyRole(user) is not { } role || role.Comp2.Rule is not { } rule)
            return null;

        return rule;
    }

    public EntityUid? TryGetSpyRule(SpyRoleComponent role)
    {
        if (role.Rule is not { } rule)
            return null;

        return rule;
    }

    public bool CanClaim(SpyBounty bounty, EntityUid user)
    {
        if (bounty.Claimed)
            return false;

        if (!ProtoMan.TryIndex(bounty.BountyProto, out var proto))
            return false;

        if (proto.JobBlacklist == null && proto.DepartmentBlacklist == null)
            return true;

        if (!_mind.TryGetMind(user, out var mind, out _))
            return false;

        if (!_job.MindTryGetJobId(mind, out var job) || job == null)
            return true;

        if (proto.JobBlacklist?.Contains(job.Value) is true)
            return false;

        if (proto.DepartmentBlacklist is not { } deptBlacklist)
            return true;

        if (!_job.TryGetAllDepartments(job.Value, out var depts))
            return true;

        return depts.All(x => !deptBlacklist.Contains(x.ID));
    }
}
