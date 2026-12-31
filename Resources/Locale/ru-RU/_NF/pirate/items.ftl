# SPDX-License-Identifier: AGPL-3.0-or-later

# Пиратские вещи и связанные с ними сущности Фронтира.

# Пиратское снаряжение
ent-ClothingOuterEVASuitPirate = пиратский скафандр ВКД
    .desc = Скафандр ВКД со встроенным шлемом, который часто используют пираты.

ent-ClothingOuterHardsuitPirateElite = элитный пиратский скафандр
    .desc = Древний элитный бронированный скафандр, созданный неизвестным бородачом и сложенный как кирпичный дом.

ent-ClothingOuterHardsuitRogue = скафандр «Плут»
    .desc = Для тех случаев, когда хочется добавить лоска в образ лихого плута.

ent-ClothingHeadHelmetHardsuitPirateElite = элитный шлем пиратского скафандра
    .desc = Элитные бронированные шлемы для любителей йо-хо-хо.

ent-ClothingHeadHardsuitRogue = шлем боевого скафандра «Плут»
    .desc = Немного космоса не выведет треуголку из моды.

ent-ClothingShoesBootsMagPirate = пиратские магнитные ботинки
    .desc = Пиратские магнитные ботинки, часто используемые при работе вне корабля, чтобы надёжно удерживаться на его корпусе.

ent-JetpackPirate = пиратский реактивный ранец
    .desc = Этот реактивный ранец скрывает ваш радиосигнал, позволяя летать в космосе незамеченным.
    .suffix = Пустой

ent-JetpackPirateFilled = пиратский реактивный ранец
    .desc = { ent-JetpackPirate.desc }
    .suffix = Полный

# Мобы, валюта и аплинк
ent-BaseMobDinosaurExpeditions = динозавр
    .desc = Загадочные гиганты из минувшей эпохи, известные своим внушительным ростом и грозным видом.

ent-SpaceCashExpedition = кредиты
    .desc = Портфель, набитый свежими купюрами прямо с цифрового монетного двора. Пахнет успехом и неуплаченными налогами.
    .suffix = Деньги

ent-Doubloon = дублон
    .desc = Грязная золотая монета, используемая для сомнительных пиратских сделок.
    .suffix = 20 ДБ

ent-Doubloon1 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 1 ДБ

ent-Doubloon5 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 5 ДБ

ent-Doubloon10 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 10 ДБ

ent-BasePirateUplink = пиратский аплинк
    .desc = Кокос с антенной?
    .suffix = Пустой

ent-BasePirateUplinkRadioDebug = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = Отладка

ent-BasePirateUplinkRadioPirateCaptain = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = 30 ДБ, Капитан пиратов

ent-BasePirateUplinkPirateCrew = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = 25 ДБ, Команда

# Пиратские сундуки, хранилища и стойки
ent-SuitStorageWallmountEVAPirate = настенное хранилище пиратского скафандра ВКД
    .desc = { ent-SuitStorageBase.desc }
    .suffix = Пиратский ВКД, Настенный

ent-SuitStorageWallmountPirateCap = настенное хранилище скафандра пиратского капитана
    .desc = { ent-SuitStorageBase.desc }
    .suffix = Капитан пиратов, Настенный

ent-CratePirateChestCannonBall = сундук с пушечными ядрами
    .desc = { ent-CratePirate.desc }
    .suffix = Заполнен

ent-CratePirateChestNFCannonBallEmp = сундук с электроядрами
    .desc = { ent-CratePirate.desc }
    .suffix = Заполнен

ent-CratePirateChestGrapeShot = сундук с картечью
    .desc = { ent-CratePirate.desc }
    .suffix = Заполнен

ent-CratePirateChestGlassShot = сундук со стеклянными ядрами
    .desc = { ent-CratePirate.desc }
    .suffix = Заполнен

ent-CrateFunHoverbikeNFPirate = ящик с ховербайком
    .desc = Сильнее, лучше, быстрее, крепче? Нет, просто быстрее, быстрее, быстрее.
    .suffix = Пират

ent-StructurePistolRackPirates = стойка для пистолетов
    .desc = Хранилище для ускоренных мер умиротворения.
    .suffix = Пират, Пустой

ent-StructurePistolRackPiratesFilled = { ent-StructurePistolRackPirates }
    .desc = { ent-StructurePistolRackPirates.desc }
    .suffix = Пират, Заполнен

# Подсумки
ent-NFPouchBase = подсумок
    .desc = Подсумок для хранения всякой мелочи.
    .suffix = Пустой

ent-NFPouchUtility = универсальный подсумок
    .desc = { ent-NFPouchBase.desc }
    .suffix = { ent-NFPouchBase.suffix }

ent-NFPouchPirate = пиратский подсумок
    .desc = { ent-NFPouchUtility.desc }
    .suffix = { ent-NFPouchUtility.suffix }

ent-NFPouchPirateCaptain = подсумок пиратского капитана
    .desc = { ent-NFPouchUtility.desc }
    .suffix = { ent-NFPouchUtility.suffix }

# Пиратский корабельный РСУ
ent-PirateShipyardRCD = корабельный РСУ «Йаррр»
    .desc = Продвинутое строительное устройство, которое быстро размещает и демонтирует стены, полы и шлюзы.

ent-BoxPirateShipyardRCD = коробка с корабельным РСУ «Йаррр»
    .desc = Коробка с совершенно новым корабельным РСУ «Йаррр». Бонусом идут два дополнительных картриджа сжатой материи!

# Боеприпасы для пиратской пушки
ent-NFAmmunitionBoxPistol45 = { ent-MagazineBoxMagnum }
    .desc = { ent-MagazineBoxMagnum.desc }

ent-NFAmmunitionBoxPistol45Rubber = { ent-MagazineBoxMagnumPractice }
    .desc = { ent-MagazineBoxMagnumPractice.desc }

ent-NFAmmunitionBoxShellShotgunBeanbag = { ent-BoxBeanbag }
    .desc = { ent-BoxBeanbag.desc }

ent-NFAmmunitionBoxShellShotgunBuckshot = { ent-BoxLethalshot }
    .desc = { ent-BoxLethalshot.desc }

ent-NFAmmunitionBoxRifle20 = { ent-MagazineBoxRifle }
    .desc = { ent-MagazineBoxRifle.desc }

ent-NFAmmunitionBoxRifle20Rubber = { ent-MagazineBoxRiflePractice }
    .desc = { ent-MagazineBoxRiflePractice.desc }

ent-NFAmmunitionBoxBigRifle20 = { ent-MagazineBoxRifleBig }
    .desc = { ent-MagazineBoxRifleBig.desc }

ent-NFAmmunitionBoxBigRifle20Rubber = { ent-MagazineBoxRiflePractice }
    .desc = { ent-MagazineBoxRiflePractice.desc }

ent-NFAmmunitionBoxBigRifle60 = { ent-MagazineBoxAntiMaterielBig }
    .desc = { ent-MagazineBoxAntiMaterielBig.desc }

ent-NFCannonBall = { ent-CannonBall }
    .desc = { ent-CannonBall.desc }
    .suffix = { ent-CannonBall.suffix }

ent-NFCannonBallGrapeshot = { ent-CannonBallGrapeshot }
    .desc = { ent-CannonBallGrapeshot.desc }
    .suffix = { ent-CannonBallGrapeshot.suffix }

ent-NFCannonBallGlassshot = { ent-CannonBallGlassshot }
    .desc = { ent-CannonBallGlassshot.desc }
    .suffix = { ent-CannonBallGlassshot.suffix }

ent-NFCannonBallEmp = электроядро
    .desc = { ent-BaseCannonBall.desc }
    .suffix = ЭМИ

ent-NFBulletCannonBallEmp = электроядро
    .desc = { ent-BaseBulletTrigger.desc }

# Пиратские гранаты
ent-PirateGrenadeBase = { ent-GrenadeBase }
    .desc = { ent-GrenadeBase.desc }

ent-PirateGrenadeRadiation = зелёная пиратская граната
    .desc = Дурно пахнущая граната, от которой кружится голова.

ent-PirateGrenadeConcussion = серая пиратская граната
    .desc = Тяжёлая граната, похожая на пушечное ядро.

ent-PirateGrenadeFire = красная пиратская граната
    .desc = Граната, горячая на ощупь; легко поджигает всё вокруг.

# Пиратское оружие ближнего боя
ent-PirateHook = пиратский крюк
    .desc = Пиратский крюк.

ent-PirateBreachingAnchor = пиратский якорь
    .desc = Большой тяжёлый якорь, чтобы сбить с ног любого, кто встанет между вами и добычей.

# Пиратское оружие (алиасы)
ent-NFWeaponRevolverPirate = { ent-WeaponRevolverPirate }
    .desc = { ent-WeaponRevolverPirate.desc }
    .suffix = Револьвер

ent-NFWeaponPistolFlintlock = { ent-WeaponPistolFlintlock }
    .desc = { ent-WeaponPistolFlintlock.desc }
    .suffix = Пистолет

ent-NFWeaponShotgunBlunderbuss = { ent-WeaponShotgunBlunderbuss }
    .desc = { ent-WeaponShotgunBlunderbuss.desc }
    .suffix = { ent-WeaponShotgunBlunderbuss.suffix }

ent-NFWeaponLauncherPirateCannon = { ent-WeaponLauncherPirateCannon }
    .desc = { ent-WeaponLauncherPirateCannon.desc }

ent-NFWeaponPistolDuplet = пистолет «Дуплет»
    .desc = Восемь патронов .45 магнум. Одно нажатие спуска даёт очередь из двух выстрелов, полной зарядки хватает на четыре очереди.

ent-NFWeaponCarbineBreeze = карабин «Бриз»
    .desc = Двуручный автоматический карабин для абордажа. Питается магазинами .50 с 15 разрывными зажигательными патронами.

# Базовые сущности подземелий
ent-WindowMurkyDungeon = окно
    .desc = Мутное стеклянное окно: сквозь него плохо видно, что происходит по ту сторону.
    .suffix = Только для подземелий, НЕ РАЗМЕЩАТЬ

ent-WindowDirectionalMurkyDungeon = направленное окно
    .desc = Мутное стеклянное окно: сквозь него плохо видно, что происходит по ту сторону.
    .suffix = Только для подземелий, НЕ РАЗМЕЩАТЬ

ent-WindoorMurkyDungeon = раздвижное окно
    .desc = Раздвижное окно с мутным стеклом: сквозь него плохо видно, что происходит по ту сторону.
    .suffix = Только для подземелий, НЕ РАЗМЕЩАТЬ

ent-AirlockGlassMurkyDungeon = стеклянный шлюз
    .desc = Шлюз с мутными стеклянными окнами: сквозь них плохо видно, что происходит по ту сторону.
    .suffix = Только для подземелий, НЕ РАЗМЕЩАТЬ

# Прочие пиратские и экспедиционные объекты
ent-ComputerShipyardBase = консоль верфи
    .desc = Используется для покупки шаттлов на средства общего бюджета карго станции.

ent-VendingMachineYarrrDrobe = ЙарррДроб
    .desc = Торговый автомат для прохвостов и любителей добычи!

ent-WoodenKeg = деревянный бочонок
    .desc = Старый заплесневелый деревянный бочонок с краном спереди.

ent-BluespaceDungeonBase = Мониторинг блюспейса НТ
    .desc = { ent-BaseStationEventShortDelay.desc }
