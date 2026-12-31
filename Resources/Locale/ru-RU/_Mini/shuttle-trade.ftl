# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleMachineGunFlatpack = упаковка корабельного пулемёта
    .desc = Упаковка для сборки корабельного пулемёта.
ent-MiniShuttleLaserFlatpack = упаковка корабельного лазерного пулемёта
    .desc = Упаковка для сборки корабельного лазерного пулемёта.
ent-MiniShuttleHarpoonFlatpack = упаковка корабельной гарпунной пушки
    .desc = Упаковка для сборки корабельной гарпунной пушки.

ent-MiniShuttleMachineGunAmmo = боеприпасы корабельного пулемёта
    .desc = Короб с боеприпасами для корабельного пулемёта. Используйте на пулемёте, чтобы пополнить боезапас.
ent-MiniShuttleLaserAmmo = боеприпасы корабельного лазерного пулемёта
    .desc = Зарядный блок для корабельного лазерного пулемёта. Используйте на пулемёте, чтобы зарядить его батарею. Сама батарея пополняется только от судовой электросети.
ent-MiniShuttleIonAmmo = боеприпасы корабельной ионной пушки
    .desc = Ионный зарядный блок для корабельной ионной пушки. Используйте на пушке, чтобы зарядить её батарею. Сама батарея пополняется только от судовой электросети.
ent-MiniShuttleAutocannonAmmo = боеприпасы корабельной автопушки
    .desc = Короб со снарядами для корабельной автопушки. Используйте на автопушке, чтобы пополнить боезапас.
ent-MiniShuttleRailgunAmmo = боеприпасы корабельного рельсотрона
    .desc = Тяжёлый снаряд для корабельного рельсотрона. Используйте на рельсотроне, чтобы перезарядить его.
ent-MiniShuttleRocketAmmo = боеприпасы корабельной ракетной установки
    .desc = Пара ракет для корабельной ракетной установки. Используйте на установке, чтобы перезарядить её.

shuttle-turret-ammo-refilled = Запас пополнен: { $turret }.
shuttle-turret-ammo-full = Запас уже полон: { $turret }.
shuttle-turret-ammo-unload = Боезапас
shuttle-turret-ammo-unloaded = Боезапас извлечён: { $turret }.

shuttle-turret-ammo-examine-rounds = Патронов: { $count }.
shuttle-turret-ammo-examine-shells = Снарядов: { $count }.
shuttle-turret-ammo-examine-rockets = Ракет: { $count }.
shuttle-turret-ammo-examine-ammo = Боеприпасов: { $count }.
shuttle-turret-ammo-examine-battery =
    Заряда хватит на [color={ $color }]{ $count }[/color] { $count ->
        [one] выстрел
        [few] выстрела
       *[other] выстрелов
    } ({ $charge } ед.).
