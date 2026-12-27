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

ship-weapon-fabricator-ui-title = Ship Weapon Fabricator
ship-weapon-fabricator-ui-blueprints = Blueprints
ship-weapon-fabricator-ui-materials = Materials
ship-weapon-fabricator-ui-no-blueprint = No blueprint installed
ship-weapon-fabricator-ui-insert-hint = Insert a blueprint board into the fabricator to start fabrication.
ship-weapon-fabricator-ui-select-hint = Insert this blueprint into the fabricator to start fabrication.
ship-weapon-fabricator-ui-installed-tag = installed
ship-weapon-fabricator-ui-result = Result: { $name }
ship-weapon-fabricator-ui-time = Fabrication: { $seconds } s
ship-weapon-fabricator-ui-seconds = { $seconds } s
ship-weapon-fabricator-ui-status-fabricating = Fabricating
ship-weapon-fabricator-ui-status-ready = Ready
ship-weapon-fabricator-ui-status-missing = Not enough materials
ship-weapon-fabricator-ui-status-no-power = No power
ship-weapon-fabricator-ui-progress = { $seconds } s remaining
ship-weapon-fabricator-ui-material = { $material }: { $have } / { $need }
ship-weapon-fabricator-ui-occupied-hint = Another blueprint is installed. Eject it to insert the selected one.
ship-weapon-fabricator-ui-busy-hint = The fabricator is busy fabricating another blueprint.
