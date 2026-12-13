// SPDX-FileCopyrightText: 2026 Casha
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Collections.Generic;
using Content.Server._Mini.AntagTokens;
using Content.Server.GameTicking.Events;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.JobUnlock;

/// <summary>
/// Keeps previously purchased job unlocks working. New purchases are no longer sold.
/// </summary>
public sealed class JobUnlockSystem : EntitySystem
{
    [Dependency] private readonly AntagTokenSystem _antagTokens = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IServerNetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        _net.RegisterNetMessage<MsgJobUnlocks>();
        SubscribeLocalEvent<GetDisallowedJobsEvent>(OnGetDisallowedJobs);
    }

    public void SendJobUnlocksIfOnline(NetUserId userId)
    {
        if (!_playerManager.TryGetSessionById(userId, out var session))
            return;

        var msg = new MsgJobUnlocks
        {
            UnlockedJobs = new HashSet<ProtoId<JobPrototype>>(_antagTokens.GetJobUnlocks(userId)),
        };

        _net.ServerSendMessage(msg, session.Channel);
    }

    private void OnGetDisallowedJobs(ref GetDisallowedJobsEvent ev)
    {
        foreach (var jobId in _antagTokens.GetJobUnlocks(ev.Player.UserId))
            ev.Jobs.Remove(jobId);
    }
}
