# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleWeaponFabricator = фабрикатор корабельного вооружения
    .desc = Промышленный станок, который собирает упаковки корабельных орудий из плат-чертежей и запасённых материалов.
ent-MiniShuttleWeaponFabricatorCircuitboard = плата фабрикатора корабельного вооружения
    .desc = Машинная плата для фабрикатора корабельного вооружения.

ent-MiniShuttleIonFlatpack = упаковка корабельной ионной пушки
    .desc = Упаковка для сборки корабельной ионной пушки.
ent-MiniShuttleGrenadeFlatpack = упаковка корабельного гранатомёта
    .desc = Упаковка для сборки корабельного гранатомёта.
ent-MiniShuttleAutocannonFlatpack = упаковка корабельной автопушки
    .desc = Упаковка для сборки корабельной автопушки.
ent-MiniShuttleRailgunFlatpack = упаковка корабельного рельсотрона
    .desc = Упаковка для сборки корабельного рельсотрона.
ent-MiniShuttlePlasmaFlatpack = упаковка корабельной плазменной пушки
    .desc = Упаковка для сборки корабельной плазменной пушки.
ent-MiniShuttleRocketFlatpack = упаковка корабельной ракетной установки
    .desc = Упаковка для сборки корабельной ракетной установки.

ship-weapon-fabricator-eject = Извлечь чертёж
ship-weapon-fabricator-busy = Фабрикатор занят.
ship-weapon-fabricator-board-occupied = В фабрикаторе уже установлен чертёж.
ship-weapon-fabricator-board-inserted = Чертёж установлен: { $name }.
ship-weapon-fabricator-board-ejected = Чертёж извлечён: { $name }.
ship-weapon-fabricator-examine-no-board = Чертёж не установлен.
ship-weapon-fabricator-examine-board = Чертёж: { $name }.
ship-weapon-fabricator-examine-fabricating = Идёт сборка, осталось { $seconds } с.
ship-weapon-fabricator-examine-unpowered = Нет питания.
ship-weapon-fabricator-examine-material = { $material }: { $have } / { $need }

ship-weapon-fabricator-ui-title = Фабрикатор корабельного вооружения
ship-weapon-fabricator-ui-blueprints = Чертежи
ship-weapon-fabricator-ui-materials = Материалы
ship-weapon-fabricator-ui-no-blueprint = Чертёж не установлен
ship-weapon-fabricator-ui-insert-hint = Вставьте плату-чертёж в фабрикатор, чтобы начать сборку.
ship-weapon-fabricator-ui-select-hint = Вставьте этот чертёж в фабрикатор, чтобы начать сборку.
ship-weapon-fabricator-ui-installed-tag = установлен
ship-weapon-fabricator-ui-result = Результат: { $name }
ship-weapon-fabricator-ui-time = Сборка: { $seconds } с
ship-weapon-fabricator-ui-seconds = { $seconds } с
ship-weapon-fabricator-ui-status-fabricating = Идёт сборка
ship-weapon-fabricator-ui-status-ready = Готов к работе
ship-weapon-fabricator-ui-status-missing = Не хватает материалов
ship-weapon-fabricator-ui-status-no-power = Нет питания
ship-weapon-fabricator-ui-progress = Осталось { $seconds } с
ship-weapon-fabricator-ui-material = { $material }: { $have } / { $need }
ship-weapon-fabricator-ui-occupied-hint = В фабрикаторе установлен другой чертёж. Извлеките его, чтобы установить выбранный.
ship-weapon-fabricator-ui-busy-hint = Фабрикатор занят сборкой другого чертежа.
