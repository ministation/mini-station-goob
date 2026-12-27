# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleWeaponFabricator = ship weapon fabricator
    .desc = An industrial machine that fabricates shuttle weapon flatpacks from blueprint boards and stored materials.
ent-MiniShuttleWeaponFabricatorCircuitboard = ship weapon fabricator circuit board
    .desc = A machine printed circuit board for a ship weapon fabricator.

ent-MiniShuttleIonFlatpack = shuttle ion cannon flatpack
    .desc = A flatpack used for constructing a shuttle ion cannon.
ent-MiniShuttleGrenadeFlatpack = shuttle grenade launcher flatpack
    .desc = A flatpack used for constructing a shuttle grenade launcher.
ent-MiniShuttleAutocannonFlatpack = shuttle autocannon flatpack
    .desc = A flatpack used for constructing a shuttle autocannon.
ent-MiniShuttleRailgunFlatpack = shuttle railgun flatpack
    .desc = A flatpack used for constructing a shuttle railgun.
ent-MiniShuttlePlasmaFlatpack = shuttle plasma cannon flatpack
    .desc = A flatpack used for constructing a shuttle plasma cannon.
ent-MiniShuttleRocketFlatpack = shuttle rocket launcher flatpack
    .desc = A flatpack used for constructing a shuttle rocket launcher.

ship-weapon-fabricator-eject = Eject blueprint
ship-weapon-fabricator-busy = The fabricator is busy.
ship-weapon-fabricator-board-occupied = The fabricator already holds a blueprint.
ship-weapon-fabricator-board-inserted = Blueprint inserted: { $name }.
ship-weapon-fabricator-board-ejected = Blueprint removed: { $name }.
ship-weapon-fabricator-examine-no-board = No blueprint inserted.
ship-weapon-fabricator-examine-board = Blueprint: { $name }.
ship-weapon-fabricator-examine-fabricating = Fabricating, { $seconds } s remaining.
ship-weapon-fabricator-examine-unpowered = No power.
ship-weapon-fabricator-examine-material = { $material }: { $have } / { $need }
