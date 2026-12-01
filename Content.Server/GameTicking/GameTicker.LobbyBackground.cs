// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.GameTicking.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

// Mini Station - lobby background selection
public sealed partial class GameTicker
{
    private static readonly string[] MiniLobbyBackgroundPaths =
    [
        // Mini: новогодний сезон - анимированное зимнее лобби из исходника владельца сервера.
        "/Textures/_Mini/Lobby/new_year.rsi",
        // Mini: обновление Лавалэнда - анимированное лобби с Колоссом.
        // "/Textures/_Mini/Lobby/lavaland.rsi",
        // Хэллоуинское кладбище вернуть на время события.
        // "/Textures/_Mini/Lobby/halloween.rsi",
        // "/Textures/_Mini/Lobby/mars.rsi",
        // "/Textures/_OS/Lobby/space-hole.rsi",
    ];

    private int _lobbyBackgroundIndex;

    [ViewVariables]
    public ProtoId<LobbyBackgroundPrototype>? LobbyBackground { get; private set; }

    private void InitializeLobbyBackground()
    {
        _lobbyBackgroundIndex = 0;
        LobbyBackground = MiniLobbyBackgroundPaths[_lobbyBackgroundIndex];
    }

    private void RandomizeLobbyBackground()
    {
        _lobbyBackgroundIndex = (_lobbyBackgroundIndex + 1) % MiniLobbyBackgroundPaths.Length;
        LobbyBackground = MiniLobbyBackgroundPaths[_lobbyBackgroundIndex];
    }
}
