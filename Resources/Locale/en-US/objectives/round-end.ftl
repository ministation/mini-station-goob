objectives-round-end-result =
    {$count ->
        [one] {$count} player with the role "{$agent}" took part in the round.
       *[other] {$count} players with the role "{$agent}" took part in the round.
    }

objectives-round-end-result-in-custody =
    {$count ->
        [one] The traitor was arrested.
       *[other] {$custody} out of {$count} traitors were arrested.
    }

objectives-player-user-named = [color=White]{$name}[/color] ([color=gray]{$user}[/color])
objectives-player-named = [color=White]{$name}[/color]

# goob
objectives-no-objectives = {$title} acted as {$agent}, but had no objectives.
objectives-with-objectives = {$title} acted as {$agent}. These were the objectives:
objectives-objective-group = Issuer: {$issuer}.
objectives-objective = Objective "{$objective}".

objectives-objective-success = Objective "{$objective}" [color=green]completed[/color] ({TOSTRING($progress, "P0")}).
objectives-objective-partial-success = Objective "{$objective}" [color=yellow]partially completed[/color] ({TOSTRING($progress, "P0")}).
objectives-objective-partial-failure = Objective "{$objective}" [color=orange]partially failed[/color] ({TOSTRING($progress, "P0")}).
objectives-objective-fail = Objective "{$objective}" [color=red]failed[/color] ({TOSTRING($progress, "P0")}).

objectives-player-in-custody = The player was arrested on the evacuation shuttle.
