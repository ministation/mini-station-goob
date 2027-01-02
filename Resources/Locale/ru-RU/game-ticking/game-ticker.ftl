game-ticker-restart-round = Перезапуск раунда...
game-ticker-start-round = Раунд начинается...
game-ticker-start-round-cannot-start-game-mode-fallback = Не удалось запустить режим { $failedGameMode }! Запускаем { $fallbackMode }...
game-ticker-start-round-cannot-start-game-mode-restart = Не удалось запустить режим { $failedGameMode }! Перезапуск раунда...
game-ticker-start-round-invalid-map = Выбранная карта { $map } не подходит для игрового режима { $mode }. Игровой режим может не функционировать как задумано...
game-ticker-unknown-role = Неизвестный
game-ticker-delay-start = Начало раунда было отложено на { $seconds } секунд.
game-ticker-pause-start = Начало раунда было приостановлено.
game-ticker-pause-start-resumed = Отсчёт начала раунда возобновлён.
game-ticker-player-join-game-message = Добро пожаловать на Космическую Станцию 14! Если вы играете впервые, обязательно нажмите ESC на клавиатуре и прочитайте правила игры, а также не бойтесь просить помощи в "Админ помощь".
game-ticker-observer-spawn-failed = Не удалось заспавнить вас наблюдателем (нет точки спавна). Перезайдите или обратитесь к администратору.
game-ticker-get-info-text =
    Ждём тебя на [color=gold]Мини-станции![/color]
    Сейчас [color=white]{ $roundId }[/color] раунд
    Сейчас играет [color=white]{ $playerCount }[/color]
    Карта: [color=white]СЕКТОР А[/color]
    Режим: [color=white]{ $gmTitle }[/color]
game-ticker-get-info-preround-text =
    Ждём тебя на [color=gold]Мини-станции![/color]
    Сейчас [color=white]{ $roundId }[/color] раунд
    Сейчас играет [color=white]{ $playerCount }[/color] ([color=white]{ $readyCount }[/color] { $readyCount ->
        [one] готов
       *[other] готовы
    })
    Карта: [color=white]СЕКТОР А[/color]
    Режим: [color=white]{ $gmTitle }[/color]
game-ticker-no-map-selected = [color=red]Карта ещё не выбрана![/color]
game-ticker-player-no-jobs-available-when-joining = При попытке присоединиться к игре ни одной роли не было доступно.
game-ticker-player-job-spawn-invalid-station = Невозможно зайти за эту роль на выбранной станции.
game-ticker-player-job-spawn-no-spawn-point = Невозможно зайти за эту роль: на станции нет корректной точки спавна для неё.
# Displayed in chat to admins when a player joins
player-join-message = Игрок { $name } зашёл!
player-first-join-message = Игрок { $name } зашёл на сервер впервые.
# Displayed in chat to admins when a player leaves
player-leave-message = Игрок { $name } вышел!
latejoin-arrival-announcement =
    { $character } ({ $job }) { GENDER($entity) ->
        [male] прибыл
        [female] прибыла
        [epicene] прибыли
       *[neuter] прибыло
    } на станцию!
latejoin-arrival-announcement-special = { $job } { $character } на палубе!
latejoin-arrival-announcement-faction =
    { $character } ({ $job }) { GENDER($entity) ->
        [male] прибыл
        [female] прибыла
        [epicene] прибыли
       *[neuter] прибыло
    }!
latejoin-arrival-sender = Станции
latejoin-arrivals-direction = Вскоре прибудет шаттл, который доставит вас на станцию.
latejoin-arrivals-direction-time = Шаттл, который доставит вас на станцию, прибудет через { $time }.
latejoin-arrivals-dumped-from-shuttle = Таинственная сила не позволяет вам улететь на шаттле прибытия.
latejoin-arrivals-teleport-to-spawn = Таинственная сила телепортирует вас с шаттла прибытия. Удачной смены!
preset-not-enough-ready-players = Не удалось запустить пресет { $presetName }. Требуется { $minimumPlayers } игроков, но готовы только { $readyPlayersCount }.
preset-no-one-ready = Не удалось запустить режим { $presetName }. Нет готовых игроков.
game-run-level-PreRoundLobby = Предраундовое лобби
game-run-level-InRound = В раунде
game-run-level-PostRound = После раунда
