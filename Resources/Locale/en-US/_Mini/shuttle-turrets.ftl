# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleMachineGun = shuttle machine gun
    .desc = A fast-firing shipboard machine gun. Tears through crew and light targets, but needs sustained fire to break hull plating.
ent-MiniShuttleLaser = shuttle laser machine gun
    .desc = A rapid-fire laser machine gun. Its frequent bolts burn crew and electronics. Every shot consumes power from the ship's grid.
ent-MiniShuttleIon = shuttle ion cannon
    .desc = An ion cannon that fires EMP shells. Disables electronics and drains batteries in a small radius on impact. Every shot consumes power from the ship's grid.
ent-MiniShuttleGrenade = shuttle grenade launcher
    .desc = An automatic grenade launcher that loads standard grenade cartridges: frag, blast, EMP, flash and baton. Its magazine holds 4 rounds and cartridges refill over time. Its shells explode on impact but are intercepted by deflector shields.
ent-MiniShuttleAutocannon = shuttle autocannon
    .desc = An upgraded medium-caliber autocannon. It fires faster and holds a longer burst against hulls and crew.
ent-MiniShuttleRailgun = shuttle railgun
    .desc = A heavy railgun. Fires a single high-velocity slug that punches through hull plating and detonates on impact.
ent-MiniShuttlePlasma = shuttle plasma cannon
    .desc = A plasma cannon. Launches magnetically contained plasma bolts that burn and explode on impact. Refuel it with plasma sheets.
ent-MiniShuttleRocket = shuttle rocket launcher
    .desc = A rocket launcher. Its explosive rockets detonate on impact but are intercepted by deflector shields.

ent-MiniShuttleHarpoon = ship harpoon cannon
    .desc = A shipboard harpoon launcher. Fired manually with the Harpoon button in shuttle console combat mode: on hitting another ship it pulls that ship toward yours. Automatic turret fire ignores it.

ent-BulletShipHarpoon = harpoon
    .desc = A heavy harpoon on a sturdy cable. Hooks onto a ship's hull.

ent-BulletShuttleMachineGun = shuttle machine gun round    .desc = A heavy machine gun round.
ent-BulletShuttleLaser = shuttle laser bolt
    .desc = A compressed laser bolt.
ent-BulletShuttleIon = shuttle ion shell
    .desc = An EMP shell that disables electronics on impact.
ent-BulletShuttleAutocannon = shuttle autocannon round
    .desc = A medium-caliber autocannon round.
ent-BulletShuttleRailgun = shuttle railgun slug
    .desc = A high-velocity railgun slug.
ent-BulletShuttlePlasma = shuttle plasma bolt
    .desc = A magnetically contained plasma bolt.
ent-BulletGrenadeShuttleRocket = shuttle rocket
    .desc = An unguided explosive rocket.

material-ammo-provider-examine = { $material }: { $amount } / { $limit } units ({ $count } / { $capacity } shots left).
shuttle-turret-examine-tier = Tier: { $tier }.
shuttle-turret-examine-speed-penalty = Speed penalty: { $speed } m/s.
shuttle-turret-limit-reached = This ship size already has the maximum number of guns ({ $limit }).
