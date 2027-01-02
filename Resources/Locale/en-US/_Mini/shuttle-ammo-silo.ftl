# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleAmmoSilo = ammo silo
    .desc = A shipboard silo that feeds matching ammunition from its storage into turrets on its shuttle while powered. Use ammo boxes, grenade cartridges, shells, rockets and plasma sheets on it to load supplies.
ent-MiniShuttleAmmoSiloCircuitboard = ammo silo circuit board
    .desc = A machine printed circuit board for an ammo silo.

shuttle-ammo-silo-examine = Ammo inside: { $count }.

shuttle-ammo-silo-inserted = Loaded: { $item }.

shuttle-ammo-silo-ui-title = Ammo Silo
shuttle-ammo-silo-ui-label-turrets = Turrets
shuttle-ammo-silo-ui-label-ammo = Ammo
shuttle-ammo-silo-ui-empty = No ammo stored
shuttle-ammo-silo-ui-eject = Take
shuttle-ammo-silo-ui-turret = { $name }: { $count } / { $capacity }
shuttle-ammo-silo-ui-rounds = Rounds: { $count }
shuttle-ammo-silo-ui-shells = Shells: { $count }
shuttle-ammo-silo-ui-grenades = Grenades: { $count }
shuttle-ammo-silo-ui-rockets = Rockets: { $count }
shuttle-ammo-silo-ui-units = Ammo: { $count }
shuttle-ammo-silo-ui-sheets = Sheets: { $count }
