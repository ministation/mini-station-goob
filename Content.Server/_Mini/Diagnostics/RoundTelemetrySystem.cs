// SPDX-License-Identifier: LicenseRef-MiniStation-1.0

using System.Text.Json.Nodes;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Server.Player;
using Robust.Shared.Configuration;

namespace Content.Server._Mini.Diagnostics;

/// <summary>
/// Пишет по одной JSON-строке в серверный лог на старт и конец раунда: номер раунда,
/// карта, пресет, число игроков и фактические значения CVar, влияющих на длину раунда.
/// Заменяет ручной разбор лога, без БД и дашборда.
/// </summary>
public sealed class RoundTelemetrySystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameMapManager _gameMapManager = default!;
    [Dependency] private readonly IPlayerManager _playerManager = default!;
    [Dependency] private readonly GameTicker _gameTicker = default!;

    private ISawmill _sawmill = default!;
    private int _peakPlayers;
    private int _lastEndedRoundId;

    public override void Initialize()
    {
        base.Initialize();

        _sawmill = Logger.GetSawmill("mini.round");
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<RoundEndedEvent>(OnRoundEnded);
    }

    public override void Update(float frameTime)
    {
        // Пик считается по уже существующему счётчику сессий, отдельного учёта игроков не нужно.
        if (_gameTicker.RunLevel == GameRunLevel.InRound)
            _peakPlayers = Math.Max(_peakPlayers, _playerManager.PlayerCount);
    }

    private void OnRoundStarted(RoundStartedEvent args)
    {
        _peakPlayers = _playerManager.PlayerCount;

        var map = _gameMapManager.GetSelectedMap();
        var line = BuildStartLine(
            args.RoundId,
            map?.ID,
            map?.MapName,
            _gameTicker.CurrentPreset?.ID,
            _playerManager.PlayerCount,
            _cfg.GetCVar(CCVars.EmergencyShuttleAutoCallTime),
            _cfg.GetCVar(CCVars.EmergencyShuttleAutoCallExtensionTime),
            _cfg.GetCVar(CCVars.GameLobbyDuration),
            _cfg.GetCVar(CCVars.RoundRestartTime));

        _sawmill.Info(line.ToJsonString());
    }

    private void OnRoundEnded(RoundEndedEvent args)
    {
        // EndRound может прийти дважды за тик из двух таймеров; строка должна остаться одна.
        if (_lastEndedRoundId == args.RoundId)
            return;

        _lastEndedRoundId = args.RoundId;
        var line = BuildEndLine(args.RoundId, args.RoundDuration, _playerManager.PlayerCount, _peakPlayers);

        _sawmill.Info(line.ToJsonString());
    }

    internal static JsonObject BuildStartLine(
        int roundId,
        string? mapId,
        string? mapName,
        string? presetId,
        int players,
        int shuttleAutoCallTime,
        int shuttleAutoCallExtensionTime,
        int lobbyDuration,
        float roundRestartTime)
    {
        return new JsonObject
        {
            ["event"] = "round_start",
            ["round_id"] = roundId,
            ["map_id"] = mapId,
            ["map_name"] = mapName,
            ["preset_id"] = presetId,
            ["players"] = players,
            [CCVars.EmergencyShuttleAutoCallTime.Name] = shuttleAutoCallTime,
            [CCVars.EmergencyShuttleAutoCallExtensionTime.Name] = shuttleAutoCallExtensionTime,
            [CCVars.GameLobbyDuration.Name] = lobbyDuration,
            [CCVars.RoundRestartTime.Name] = roundRestartTime,
        };
    }

    internal static JsonObject BuildEndLine(int roundId, TimeSpan duration, int players, int peakPlayers)
    {
        return new JsonObject
        {
            ["event"] = "round_end",
            ["round_id"] = roundId,
            ["duration_seconds"] = Math.Round(duration.TotalSeconds, 1),
            ["players"] = players,
            ["peak_players"] = peakPlayers,
        };
    }
}