// SPDX-FileCopyrightText: 2026 Casha
// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using Content.Server._Mini.AntagTokens;
using Content.Shared._Mini.AntagUnlock;
using Content.Shared.Players.PlayTimeTracking;
using Content.Shared.Roles;
using Robust.Server.Player;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Mini.AntagUnlock;

/// <summary>
/// Sends donor level and previously purchased antag unlocks. New early unlocks are no longer sold.
/// </summary>
public sealed class AntagUnlockSystem : EntitySystem
{
    [Dependency] private readonly AntagTokenSystem _antagTokens = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IServerNetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();

        _net.RegisterNetMessage<MsgAntagUnlocks>();
        _net.RegisterNetMessage<MsgDonateSponsorLevel>();
    }

    public void SendAntagUnlocks(ICommonSession session)
    {
        var msg = new MsgAntagUnlocks
        {
            UnlockedAntags = new HashSet<ProtoId<AntagPrototype>>(_antagTokens.GetAntagUnlocks(session.UserId)),
        };

        _net.ServerSendMessage(msg, session.Channel);
    }

    public void SendAntagUnlocksIfOnline(NetUserId userId)
    {
        if (_playerManager.TryGetSessionById(userId, out var session))
            SendAntagUnlocks(session);
    }

    public void SendDonateSponsorLevel(ICommonSession session)
    {
        var msg = new MsgDonateSponsorLevel
        {
            Level = _antagTokens.GetEffectiveSponsorLevel(session.UserId),
        };

        _net.ServerSendMessage(msg, session.Channel);
    }

    public void SendDonateSponsorLevelIfOnline(NetUserId userId)
    {
        if (_playerManager.TryGetSessionById(userId, out var session))
            SendDonateSponsorLevel(session);
    }

    public void SendRoleBypassState(ICommonSession session)
    {
        SendDonateSponsorLevel(session);
        SendAntagUnlocks(session);
    }

    public void SendRoleBypassStateIfOnline(NetUserId userId)
    {
        if (_playerManager.TryGetSessionById(userId, out var session))
            SendRoleBypassState(session);
    }
}
