# SPDX-License-Identifier: AGPL-3.0-or-later

ent-MiniShuttleMachineGunFlatpack = shuttle machine gun flatpack
    .desc = A flatpack used for constructing a shuttle machine gun.
ent-MiniShuttleHarpoonFlatpack = shuttle harpoon cannon flatpack
    .desc = A flatpack used for constructing a shuttle harpoon cannon.
ent-MiniShuttleLaserFlatpack = shuttle laser machine gun flatpack
    .desc = A flatpack used for constructing a shuttle laser machine gun.

ent-MiniShuttleMachineGunAmmo = shuttle machine gun ammo
    .desc = A box of 500 rounds for a shuttle machine gun. Use it on the gun to reload.
ent-MiniShuttleLaserAmmo = shuttle laser machine gun ammo
    .desc = A charged battery pack for a shuttle laser machine gun. Use it on the gun to refill its battery. The battery itself recharges only from the ship's grid.
ent-MiniShuttleIonAmmo = shuttle ion cannon ammo
    .desc = An ion battery pack for a shuttle ion cannon. Use it on the cannon to refill its battery. The battery itself recharges only from the ship's grid.
ent-MiniShuttleAutocannonAmmo = shuttle autocannon ammo
    .desc = A box of 100 shells for a shuttle autocannon. Use it on the cannon to reload.
ent-MiniShuttleRailgunAmmo = shuttle railgun ammo
    .desc = A box of 25 heavy slugs for a shuttle railgun. Use it on the railgun to reload it.
ent-MiniShuttleRocketAmmo = shuttle rocket launcher ammo
    .desc = A box of 10 rockets for a shuttle rocket launcher. Use it on the launcher to reload it.

shuttle-turret-ammo-refilled = Replenished: { $turret }.
shuttle-turret-ammo-full = Already full: { $turret }.
shuttle-turret-ammo-unload = Ammo
shuttle-turret-ammo-unloaded = Removed ammo: { $turret }.

shuttle-turret-ammo-examine-rounds = Rounds: { $count }.
shuttle-turret-ammo-examine-shells = Shells: { $count }.
shuttle-turret-ammo-examine-rockets = Rockets: { $count }.
shuttle-turret-ammo-examine-ammo = Ammo: { $count }.
shuttle-turret-ammo-examine-battery =
    Charge for [color={ $color }]{ $count }[/color] { $count ->
        [one] shot
       *[other] shots
    } ({ $charge } units).
