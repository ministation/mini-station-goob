// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._NF.GameTicking.Rules.Components;
using Content.Server._NF.Pirate.Components;
using Content.Server._NF.Roles.Components;
using Content.Server.Antag;
using Content.Server.Roles;
using Content.Shared.Mind.Components;
using Robust.Server.Player;

namespace Content.Server._NF.Pirate.Systems;

/// <summary>
/// Rule-independent system that ensures if auto-pirates get added, the rules get set up properly.
/// </summary>
public sealed partial class AutoPirateSystem : EntitySystem
{
    [Dependency] private readonly AntagSelectionSystem _antag = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly RoleSystem _roles = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AutoPirateComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<AutoPirateFirstMateComponent, MindAddedMessage>(OnFirstMateMindAdded);
        SubscribeLocalEvent<AutoPirateCaptainComponent, MindAddedMessage>(OnCaptainMindAdded);
    }

    private void OnMindAdded(EntityUid uid, AutoPirateComponent comp, MindAddedMessage args)
    {
        OnPirateMindAdded(uid, args);
    }

    private void OnFirstMateMindAdded(EntityUid uid, AutoPirateFirstMateComponent comp, MindAddedMessage args)
    {
        OnPirateMindAdded(uid, args);
    }

    private void OnCaptainMindAdded(EntityUid uid, AutoPirateCaptainComponent comp, MindAddedMessage args)
    {
        OnPirateMindAdded(uid, args);
    }

    private void OnPirateMindAdded(EntityUid uid, MindAddedMessage args)
    {
        if (!_player.TryGetSessionById(args.Mind.Comp.UserId, out var session))
            return;

        // Don't stack pirate roles if the same mind is re-added to an auto-pirate body.
        if (_roles.MindHasRole<NFPirateRoleComponent>(args.Mind.Owner))
            return;

        _antag.ForceMakeAntag<NFPirateRuleComponent>(session, "NFPirate", uid);
    }
}
