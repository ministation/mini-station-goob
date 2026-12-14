objectives-round-end-result =
    { $count ->
        [one] В раунде играл { $count } игрок с ролью «{ $agent }».
        [few] В раунде играли { $count } игрока с ролью «{ $agent }».
       *[other] В раунде играли { $count } игроков с ролью «{ $agent }».
    }
objectives-round-end-result-in-custody =
    { $count ->
        [one] Предатель арестован.
       *[other] Арестовано { $custody } из { $count } предателей.
    }
objectives-player-user-named = [color=White]{ $name }[/color] ([color=gray]{ $user }[/color])
objectives-player-named = [color=White]{ $name }[/color]
objectives-no-objectives = Как { $agent } действует { $title }, но целей у игрока не было.
objectives-with-objectives = Как { $agent } действует { $title }. Вот какие цели были поставлены:
objectives-objective-group = Заказчик: { $issuer }.
objectives-objective = Цель «{ $objective }».
objectives-objective-success = Цель «{ $objective }» [color=green]выполнена[/color] ({ TOSTRING($progress, "P0") }).
objectives-objective-partial-success = Цель «{ $objective }» [color=yellow]выполнена частично[/color] ({ TOSTRING($progress, "P0") }).
objectives-objective-partial-failure = Цель «{ $objective }» [color=orange]провалена частично[/color] ({ TOSTRING($progress, "P0") }).
objectives-objective-fail = Цель «{ $objective }» [color=red]провалена[/color] ({ TOSTRING($progress, "P0") }).
objectives-player-in-custody = Игрок попал под стражу на эвакуационном шаттле.
