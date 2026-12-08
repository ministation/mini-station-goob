// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.Chat.Managers;
using Content.Shared.CCVar;
using Robust.Server;
using Robust.Server.Player;
using Robust.Server.ServerStatus;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.ServerUpdates;

/// <summary>
/// Responsible for restarting the server periodically or for update, when not disruptive.
/// </summary>
/// <remarks>
/// This was originally only designed for restarting on *update*,
/// but now also handles periodic restarting to keep server uptime via <see cref="CCVars.ServerUptimeRestartMinutes"/>.
/// Update restarts are limited to the nightly window at <see cref="CCVars.UpdateRestartHour"/> so that
/// a pending update does not kick players at a random time of day.
/// </remarks>
public sealed class ServerUpdateManager : IPostInjectInit
{
    [Dependency] private readonly IGameTiming _gameTiming = default!;
    [Dependency] private readonly IWatchdogApi _watchdog = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly IBaseServer _server = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly ILogManager _logManager = default!;

    private ISawmill _sawmill = default!;

    [ViewVariables]
    private bool _updateOnRoundEnd;

    private TimeSpan? _restartTime;

    private TimeSpan _uptimeRestart;

    private int _restartHour;

    private bool _shutdownRequested;

    /// <summary>
    /// Minutes into the update window after which a pending update is applied even mid-round,
    /// so an update received during the day is never postponed to the next night.
    /// </summary>
    public const int UpdateWindowForceMinutes = 55;

    public void Initialize()
    {
        _watchdog.UpdateReceived += WatchdogOnUpdateReceived;
        _playerManager.PlayerStatusChanged += PlayerManagerOnPlayerStatusChanged;

        _cfg.OnValueChanged(
            CCVars.ServerUptimeRestartMinutes,
            minutes => _uptimeRestart = TimeSpan.FromMinutes(minutes),
            true);

        _cfg.OnValueChanged(
            CCVars.UpdateRestartHour,
            hour => _restartHour = hour,
            true);
    }

    public void Update()
    {
        if (_restartTime != null)
        {
            if (_restartTime < _gameTiming.RealTime)
            {
                DoShutdown();
            }

            return;
        }

        var now = DateTime.Now;
        var updateRestartDue = _updateOnRoundEnd && InUpdateWindow(now, _restartHour);
        if (updateRestartDue)
        {
            // Also arms the empty-server restart when the window opens, so nobody has to connect or leave first.
            ServerEmptyUpdateRestartCheck("update window");
        }

        if (ShouldShutdownDueToUptime())
        {
            ServerEmptyUpdateRestartCheck("uptime");
        }
        else if (updateRestartDue && AtUpdateWindowEnd(now, _restartHour))
        {
            // The nightly window is closing and the update would otherwise be carried over to the next day.
            DoShutdown();
        }
    }

    /// <summary>
    /// Notify that the round just ended, which is a great time to restart if necessary!
    /// </summary>
    /// <returns>True if the server is going to restart.</returns>
    public bool RoundEnded()
    {
        if (ShouldShutdownDueToUptime() || (_updateOnRoundEnd && InUpdateWindow(DateTime.Now, _restartHour)))
        {
            DoShutdown();
            return true;
        }

        return false;
    }

    private void PlayerManagerOnPlayerStatusChanged(object? sender, SessionStatusEventArgs e)
    {
        switch (e.NewStatus)
        {
            case SessionStatus.Connected:
                if (_restartTime != null)
                    _sawmill.Debug("Aborting server restart timer due to player connection");

                _restartTime = null;
                break;
            case SessionStatus.Disconnected:
                ServerEmptyUpdateRestartCheck("last player disconnect");
                break;
        }
    }

    private void WatchdogOnUpdateReceived()
    {
        _chatManager.DispatchServerAnnouncement(Loc.GetString("server-updates-received"));
        _updateOnRoundEnd = true;
        ServerEmptyUpdateRestartCheck("update notification");
    }

    /// <summary>
    ///     Checks whether there are still players on the server,
    /// and if not starts a timer to automatically reboot the server if an update is available.
    /// </summary>
    private void ServerEmptyUpdateRestartCheck(string reason)
    {
        // Can't simple check the current connected player count since that doesn't update
        // before PlayerStatusChanged gets fired.
        // So in the disconnect handler we'd still see a single player otherwise.
        var playersOnline = _playerManager.Sessions.Any(p => p.Status != SessionStatus.Disconnected);
        var updateRestartDue = _updateOnRoundEnd && InUpdateWindow(DateTime.Now, _restartHour);
        if (playersOnline || !(updateRestartDue || ShouldShutdownDueToUptime()))
        {
            // Still somebody online, or the update window has not opened yet.
            return;
        }

        if (_restartTime != null)
        {
            // Do nothing because we already have a timer running.
            return;
        }

        var restartDelay = TimeSpan.FromSeconds(_cfg.GetCVar(CCVars.UpdateRestartDelay));
        _restartTime = restartDelay + _gameTiming.RealTime;

        _sawmill.Debug("Started server-empty restart timer due to {Reason}", reason);
    }

    private void DoShutdown()
    {
        if (_shutdownRequested)
            return;

        _shutdownRequested = true;
        _sawmill.Debug($"Shutting down via {nameof(ServerUpdateManager)}!");
        var reason = _updateOnRoundEnd ? "server-updates-shutdown" : "server-updates-shutdown-uptime";
        _server.Shutdown(Loc.GetString(reason));
    }

    /// <summary>
    /// Whether an update restart is allowed at the given local time. A negative hour disables the window.
    /// </summary>
    public static bool InUpdateWindow(DateTime now, int windowHour)
    {
        return windowHour < 0 || now.Hour == windowHour;
    }

    /// <summary>
    /// Last minutes of the update window: a pending update is applied even mid-round, so it is not delayed for a day.
    /// </summary>
    public static bool AtUpdateWindowEnd(DateTime now, int windowHour)
    {
        return windowHour >= 0 && now.Hour == windowHour && now.Minute >= UpdateWindowForceMinutes;
    }

    private bool ShouldShutdownDueToUptime()
    {
        return _uptimeRestart != TimeSpan.Zero && _gameTiming.RealTime > _uptimeRestart;
    }

    void IPostInjectInit.PostInject()
    {
        _sawmill = _logManager.GetSawmill("restart");
    }
}
