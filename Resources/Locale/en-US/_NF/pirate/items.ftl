# SPDX-License-Identifier: AGPL-3.0-or-later

# Pirate items and related Frontier entities. English mirror of the Russian entries.

# Pirate gear
ent-ClothingOuterEVASuitPirate = pirate EVA suit
    .desc = An EVA suit with a built-in helmet commonly used by pirates.

ent-ClothingOuterHardsuitPirateElite = elite pirate hardsuit
    .desc = An ancient elite armored hardsuit, designed by an unknown bearded man and built like a brick house.

ent-ClothingOuterHardsuitRogue = rogue suit
    .desc = For when you really need to put the dashing into dashing rogue.

ent-ClothingHeadHelmetHardsuitPirateElite = elite pirate hardsuit helmet
    .desc = Elite armored hardsuit helmets for yo-hoers.

ent-ClothingHeadHardsuitRogue = Rogue combat suit helmet
    .desc = Little space won't keep a tricorn out of style

ent-ClothingShoesBootsMagPirate = pirate magboots
    .desc = Pirate magnetic boots, often used during extravehicular activity to ensure the user remains safely attached to the vehicle.

ent-JetpackPirate = pirate jetpack
    .desc = This jetpack hides your radar signature, allowing you to fly undetected in outer space.
    .suffix = Empty

ent-JetpackPirateFilled = pirate jetpack
    .desc = { ent-JetpackPirate.desc }
    .suffix = Filled

# Mobs, currency and uplink
ent-BaseMobDinosaurExpeditions = dinosaur
    .desc = Enigmatic behemoths from a bygone era, known for their imposing stature and formidable presence.

ent-SpaceCashExpedition = spesos
    .desc = A briefcase full of bills fresh from the digital mint. Smells like success and unpaid taxes.
    .suffix = Money

ent-Doubloon = doubloon
    .desc = A dirty gold coin used for nefarious pirate exchanges.
    .suffix = 20 DB

ent-Doubloon1 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 1 DB

ent-Doubloon5 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 5 DB

ent-Doubloon10 = { ent-Doubloon }
    .desc = { ent-Doubloon.desc }
    .suffix = 10 DB

ent-BasePirateUplink = pirate uplink
    .desc = A coconut with an antenna?
    .suffix = Empty

ent-BasePirateUplinkRadioDebug = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = DEBUG

ent-BasePirateUplinkRadioPirateCaptain = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = 30 DB, P. Captain

ent-BasePirateUplinkPirateCrew = { ent-BasePirateUplink }
    .desc = { ent-BasePirateUplink.desc }
    .suffix = 25 DB, Crew

# Pirate chests, storage units and racks
ent-SuitStorageWallmountEVAPirate = pirate EVA suit wallstorage unit
    .desc = { ent-SuitStorageBase.desc }
    .suffix = Pirate EVA, Wallmount

ent-SuitStorageWallmountPirateCap = pirate captain's hardsuit wallstorage unit
    .desc = { ent-SuitStorageBase.desc }
    .suffix = Pirate Captain, Wallmount

ent-CratePirateChestCannonBall = cannonball chest
    .desc = { ent-CratePirate.desc }
    .suffix = Filled

ent-CratePirateChestNFCannonBallEmp = shockshot chest
    .desc = { ent-CratePirate.desc }
    .suffix = Filled

ent-CratePirateChestGrapeShot = grapeshot chest
    .desc = { ent-CratePirate.desc }
    .suffix = Filled

ent-CratePirateChestGlassShot = glassshot chest
    .desc = { ent-CratePirate.desc }
    .suffix = Filled

ent-CrateFunHoverbikeNFPirate = hoverbike crate
    .desc = Harder, better, faster, stronger? No, just faster, faster, faster.
    .suffix = Pirate

ent-StructurePistolRackPirates = sidearm rack
    .desc = A storage unit for expedited pacification measures.
    .suffix = Pirate, Empty

ent-StructurePistolRackPiratesFilled = { ent-StructurePistolRackPirates }
    .desc = { ent-StructurePistolRackPirates.desc }
    .suffix = Pirate, Filled

# Pouches
ent-NFPouchBase = pouch
    .desc = A pouch for organizing miscellaneous items.
    .suffix = Empty

ent-NFPouchUtility = utility pouch
    .desc = { ent-NFPouchBase.desc }
    .suffix = { ent-NFPouchBase.suffix }

ent-NFPouchPirate = pirate's pouch
    .desc = { ent-NFPouchUtility.desc }
    .suffix = { ent-NFPouchUtility.suffix }

ent-NFPouchPirateCaptain = pirate captain's pouch
    .desc = { ent-NFPouchUtility.desc }
    .suffix = { ent-NFPouchUtility.suffix }

# Pirate shipyard RCD
ent-PirateShipyardRCD = pirate shipyard RCD
    .desc = An advanced construction device which can place/remove walls, floors, and airlocks quickly.

ent-BoxPirateShipyardRCD = pirate shipyard RCD box
    .desc = A box containing a brand new pirate shipyard RCD. With two extra compressed matter cartridges included for free!

# Pirate cannon ammunition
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

ent-NFCannonBallEmp = shockshot
    .desc = { ent-BaseCannonBall.desc }
    .suffix = EMP

ent-NFBulletCannonBallEmp = shockshot
    .desc = { ent-BaseBulletTrigger.desc }

# Pirate grenades
ent-PirateGrenadeBase = { ent-GrenadeBase }
    .desc = { ent-GrenadeBase.desc }

ent-PirateGrenadeRadiation = green pirate grenade
    .desc = A foul-smelling grenade that makes you feel fuzzy.

ent-PirateGrenadeConcussion = gray pirate grenade
    .desc = A solid grenade that feels like a cannonball.

ent-PirateGrenadeFire = red pirate grenade
    .desc = A grenade that is hot to the touch and prone to catch things on fire.

# Pirate melee weapons
ent-PirateHook = pirate hook
    .desc = A pirate hook.

ent-PirateBreachingAnchor = pirate anchor
    .desc = A large, heavy anchor to beat down anyone and anything standing between you and your plunder.

# Pirate weapons (aliases)
ent-NFWeaponRevolverPirate = { ent-WeaponRevolverPirate }
    .desc = { ent-WeaponRevolverPirate.desc }

ent-NFWeaponPistolFlintlock = { ent-WeaponPistolFlintlock }
    .desc = { ent-WeaponPistolFlintlock.desc }

ent-NFWeaponShotgunBlunderbuss = { ent-WeaponShotgunBlunderbuss }
    .desc = { ent-WeaponShotgunBlunderbuss.desc }
    .suffix = { ent-WeaponShotgunBlunderbuss.suffix }

ent-NFWeaponLauncherPirateCannon = { ent-WeaponLauncherPirateCannon }
    .desc = { ent-WeaponLauncherPirateCannon.desc }

ent-NFWeaponPistolDuplet = Duplet pistol
    .desc = Two barrels, two quick shots. Takes two .45 Magnum rounds.

ent-NFWeaponCarbineBreeze = Breeze carbine
    .desc = A short bolt-action carbine for boarding parties. Holds five .20 rifle rounds. Wield with both hands.

# Base dungeon entities
ent-WindowMurkyDungeon = window
    .desc = A murky glass window, it's hard to see what's on the other side.
    .suffix = Dungeon only, DO NOT MAP

ent-WindowDirectionalMurkyDungeon = directional window
    .desc = A murky glass window, it's hard to see what's on the other side.
    .suffix = Dungeon only, DO NOT MAP

ent-WindoorMurkyDungeon = windoor
    .desc = A windoor with murky glass, it's hard to see what's on the other side.
    .suffix = Dungeon only, DO NOT MAP

ent-AirlockGlassMurkyDungeon = glass airlock
    .desc = An airlock with murky glass windows, it's hard to see what's on the other side.
    .suffix = Dungeon only, DO NOT MAP

# Other pirate and expedition objects
ent-ComputerShipyardBase = shipyard console
    .desc = Used to purchase shuttles using the station cargo budget.

ent-VendingMachineYarrrDrobe = YarrrDrobe
    .desc = A vending machine for skallywags and booty lovers!

ent-WoodenKeg = wooden keg
    .desc = A musty old wooden keg, with a tap attached to the front.

ent-BluespaceDungeonBase = NT Bluespace Monitoring
    .desc = { ent-BaseStationEventShortDelay.desc }
