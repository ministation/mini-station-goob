# Donor pet sprites

Anteater is taken from the SUNRISE Station repository:
https://github.com/space-sunrise/sunrise-station/tree/master/Resources/Textures/_Sunrise/Mobs/Pets

The other sprites come from OpenGameArt, Arcane, Goobstation, tgstation and Dead Space 14, and are converted to 32x32 RSI:

- mushroom.rsi: "Mushroom walker" by Sevarihk, CC-BY-4.0
  https://opengameart.org/content/lpc-bears-deer-lions-and-more
- bluejay.rsi: "[LPC] Birds" by bluecarrot16, commissioned by castelonia, OGA-BY-3.0
  https://opengameart.org/content/lpc-birds
- slime.rsi: small resprite built from the R&D Smile slime (Mobs/Aliens/slimes.rsi):
  rainbow_baby_slime body and aslime-_3 face, CC-BY-SA-3.0.
  https://github.com/ArcaneSS14/arcane-new/blob/master/Resources/Textures/Mobs/Aliens/slimes.rsi/meta.json
- slime_blue.rsi, slime_yellow.rsi, slime_red.rsi, slime_purple.rsi, slime_orange.rsi, slime_pink.rsi,
  slime_cyan.rsi, slime_teal.rsi, slime_grey.rsi, slime_black.rsi:
  recolors of the same R&D Smile body and face, CC-BY-SA-3.0.
  The grey variant is restyled as cool silver and the black one as violet-blue obsidian.
- slime_cosmic.rsi, slime_gold.rsi:
  derivatives of the same R&D Smile sprite, CC-BY-SA-3.0: cosmic indigo with a nebula gradient,
  twinkling stars and starry eyes; gold with a golden crown and twinkling sparkles. Shape, face
  placement, four directions and animation timing are kept from the R&D Smile slime.
- legion_skull.rsi: legion skull from Arcane (Lavaland mobs), CC-BY-SA-3.0
  https://github.com/ArcaneSS14/arcane-new/blob/master/Resources/Textures/_Lavaland/Mobs/legion.rsi/meta.json
- crayfish.rsi: crab from tgstation, CC-BY-SA-3.0
  https://github.com/tgstation/tgstation/commit/53d1f1477d22a11a99c6c6924977cd431075761b
  Recolored red for tgstation.
- goldfish.rsi: goldfish sprite from the Goobstation fishing assets, CC-BY-SA-3.0.
  The slime body is from Arcane slimes.rsi, recolored blue and without a face.
- rouge.rsi: three-headed snake from Dead Space 14, CC-BY-SA-3.0
  https://github.com/dead-space-server/dead-space-14/blob/master/Resources/Textures/_DeadSpace/Mobs/Pets/rouge.rsi
  The original sprite is from Paradise (ss220-space/Paradise, icons/mob/pets.dmi).
- tree_frog.rsi, axolotl.rsi: original code-drawn pixel art for Mini Station, CC-BY-SA-3.0.
  Both have four directions, a four-frame moving animation at 0.15s and a dead state.

The original meta.json files are kept next to each RSI and carry the license and
copyright fields. Do not strip them when editing these sprites.

All slime variants above (the eleven recolors and the two new level 5 pets) were resprited
for Mini Station as smaller versions of the current R&D Smile slime: each uses the
rainbow_baby_slime body silhouette and aslime-_3 face, recolored into the variant palette
(body about 19x16 inside a 32x32 cell instead of the old 23x20). The icon state shows four
directions, moving uses four frames at 0.15s taken from the R&D Smile squash/stretch poses
(rest, squeeze, stretch, squeeze), and dead uses the squashed R&D Smile dead pose in the
variant palette. The gold variant adds a golden crown and twinkling sparkles on top of the
body; the cosmic variant adds a nebula gradient and twinkling stars, with starry eyes.
goldfish.rsi is not changed here; its prototype only gains the Jiggle component.

The RSI schema (RobustToolbox/Schemas/rsi.json) accepts only the Creative Commons
licenses listed there. The bluejay is therefore declared as CC-BY-3.0 (OGA-BY-3.0
is a CC-BY-3.0 derivative), and the SUNRISE anteater, whose original meta.json
says CLA, as the repository default CC-BY-SA-3.0. The copyright fields keep the
original authors and source links.
