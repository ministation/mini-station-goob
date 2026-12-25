pirate-bounty-console-menu-title = Консоль пиратских наград
pirate-bounty-console-accept-button-chest = Вызвать сундук
pirate-bounty-console-accept-button-label = Принять
pirate-bounty-console-skip-button-text = Пропустить
pirate-bounty-console-skip-button-accepted = Отменить
pirate-bounty-console-reward-label = Награда: [color=limegreen]{$reward} DB[/color]
pirate-bounty-console-manifest-label = Список: [color=orange]{$item}[/color]
pirate-bounty-console-manifest-entry =
    { $amount ->
        [1] {$item}
        *[other] {$item} x{$amount}
    }
pirate-bounty-console-manifest-reward = Награда: {$reward} DB
pirate-bounty-console-description-label = [color=gray]{$description}[/color]
pirate-bounty-console-id-label = {$id}

pirate-bounty-console-flavor-left = Иди и грабь, пират! Долой NT!
pirate-bounty-console-flavor-right = v0.0.1a

pirate-bounty-chest-name = пиратский сундук награды ({$id})
pirate-bounty-chest-description-start = На сундуке вырезаны следующие слова:
pirate-bounty-chest-manifest-entry =
    { $amount ->
        [1] - {$item}
        *[other] - {$item} x{$amount}
    }

pirate-bounty-manifest-name = пиратское напоминание о награде ({$id})
pirate-bounty-manifest-header = [font size=14][bold]Пиратский запрос на награду[/bold] ({$id})[/font]
pirate-bounty-manifest-list-start = Что нужно добыть:
pirate-bounty-manifest-entry =
    { $amount ->
        [1] - {$item}
        *[other] - {$item} x{$amount}
    }
