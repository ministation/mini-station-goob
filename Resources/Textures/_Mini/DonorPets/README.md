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

The original meta.json files are kept next to each RSI and carry the license and
copyright fields. Do not strip them when editing these sprites.

All 13 pet slimes adapt the shading and silhouettes of Smile from arcane-new
(rainbow_baby_slime frames
0, 10, 13 and 16 and rainbow_baby_slime_dead) and adapted aslime-_3 faces.
The body is translucent, with a more transparent belly and solid facial details.
The resting body is 19x16 in a 32x32 cell. Each direction has four frames
at 0.15s with a fixed baseline. The back and dead poses have no face.
Gold keeps its crown and sparkles; cosmic keeps its nebula and stars.
goldfish.rsi is not changed here; its prototype only gains the Jiggle component.

The RSI schema (RobustToolbox/Schemas/rsi.json) accepts only the Creative Commons
licenses listed there. The bluejay is therefore declared as CC-BY-3.0 (OGA-BY-3.0
is a CC-BY-3.0 derivative), and the SUNRISE anteater, whose original meta.json
says CLA, as the repository default CC-BY-SA-3.0. The copyright fields keep the
original authors and source links.
