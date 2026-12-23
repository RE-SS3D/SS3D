# /tg/station sound clips

Sound effects from [/tg/station](https://github.com/tgstation/tgstation), kept here as the reference set for the [Sound Bible](../README.md). They sit outside `Assets/`, so Unity doesn't import them and they never ship in a build. A clip goes into the game by being imported under `Assets/Art/Sound/`, with a row in that folder's `ATTRIBUTIONS.md`.

## Licence

/tg/station's README says: "All assets including icons and sound are under a [Creative Commons 3.0 BY-SA license](https://creativecommons.org/licenses/by-sa/3.0/) unless otherwise indicated." Every clip here falls under that default except `effects/blob/blobattack.ogg`, which /tg/ credits in its `attributions.txt`: "SlimeAtk.WAV" by Jamius ([freesound 41530](https://freesound.org/people/Jamius/sounds/41530/)), CC-BY-4.0. None comes from the files /tg/ credits separately in its `ambience/license.txt`, `weapons/attributions.txt` or `voice/credits.txt`.

## Layout and source

`sound/` keeps the folder layout of an older /tg/station `sound/` folder, where clips live directly in folders such as `items/welder.ogg` and `machines/airlock.ogg`. Current /tg/ code uses deeper paths, such as `sound/items/tools/welder.ogg`. Each Sound Bible row names the path the current code uses.

Only the clips a Sound Bible row names are here: 212 files, 7.7 MB. All but three come from the pack (2,599 files, 81 MB). To add one, name it in a row in `../build_sound_bible.py` and build with `--pack` pointing at a /tg/ `sound/` folder. The build copies in any clip that's missing.

The pack has no `machines/gravgen/` folder, so the gravity generator's three hum clips (`grav_gen_start.ogg`, `grav_gen_mid1.ogg`, `grav_gen_end.ogg`) were taken from current /tg/'s [sound/machines/gravgen](https://github.com/tgstation/tgstation/tree/master/sound/machines/gravgen), under the same licence.
