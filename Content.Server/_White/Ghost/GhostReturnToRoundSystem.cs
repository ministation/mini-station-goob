// SPDX-FileCopyrightText: 2026 Space Station 14 Contributors
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._White;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._White.Ghost;

public sealed class GhostReturnToRoundSystem : EntitySystem
{
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly IAdminLogManager _adminLogger = default!;
    [Dependency] private readonly IGameTiming _gameTiming = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        SubscribeNetworkEvent<GhostReturnToRoundRequest>(OnGhostReturnToRoundRequest);
    }

    private void OnGhostReturnToRoundRequest(GhostReturnToRoundRequest msg, EntitySessionEventArgs args)
    {
        var uid = args.SenderSession.AttachedEntity;

        if (uid == null || !TryComp<GhostComponent>(uid.Value, out var ghost))
            return;

        TryGhostReturnToRound(args.SenderSession, ghost, out var message, out var wrappedMessage);

        _chatManager.ChatMessageToOne(
            Shared.Chat.ChatChannel.Server,
            message,
            wrappedMessage,
            default,
            false,
            args.SenderSession.Channel,
            Color.Red);
    }

    private void TryGhostReturnToRound(ICommonSession session, GhostComponent ghost, out string message, out string wrappedMessage)
    {
        var timeUntilRespawn = _cfg.GetCVar(WhiteCVars.GhostRespawnTime);
        // TimeOfDeath is on the RealTime clock; CurTime lags behind while the server is auto-paused empty.
        var timePast = (_gameTiming.RealTime - ghost.TimeOfDeath).TotalMinutes;
        if (timePast < timeUntilRespawn)
        {
            message = Loc.GetString("ghost-respawn-time-left", ("time", (int) (timeUntilRespawn - timePast)));
            wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", message));
            return;
        }

        Get<GameTicker>().Respawn(session);

        _adminLogger.Add(LogType.Mind, LogImpact.Medium, $"{Loc.GetString("ghost-respawn-log-return-to-lobby", ("userName", session.Name))}");

        message = Loc.GetString("ghost-respawn-success");
        wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", $"{message} {Loc.GetString("ghost-respawn-window-rules-footer")}"));
    }
}
