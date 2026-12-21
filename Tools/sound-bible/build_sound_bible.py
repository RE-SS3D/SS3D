#!/usr/bin/env python3
"""Builds the Sound Bible: SS3D's clips next to /tg/station's, one row per action, in index.html.

    python3 Tools/sound-bible/build_sound_bible.py [--pack PATH] [--ffmpeg PATH]

Reads SS3D clips from Assets/Art/Sound/ and /tg/ clips from tgstation/sound/ beside this script. A /tg/ clip a row
names that isn't there yet is copied in from --pack (a /tg/station `sound/` folder; env SS3D_TG_SOUND_PACK).
ffmpeg (PATH, --ffmpeg or env FFMPEG) draws the waveforms; without it the page has none.
Rewrites sfx-choices.json in the canonical form the page saves, and bakes it into the page.
Standard library only. See README.md.
"""
import argparse, array, json, os, re, shutil, subprocess, sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
ROOTS = {"ss3d": "Assets/Art/Sound/", "tg": "Tools/sound-bible/tgstation/sound/"}

def rng(fmt, a, b):
    return [fmt.format(i) for i in range(a, b + 1)]


# status: same | swap | add | notinpack | keep | wire
# Each entry: (event, status, ss3d clips, tg clips, tg code reference, note[, suggestion])
# suggestion: "ss3d" | "tg" | "all" | "silent" | "none" | explicit list of "side/path" keys.
# Without one, it follows the status (see DEFAULT_REC).
D = {}
D["Doors & switches"] = [
    ("Airlock opens", "same", ["World/Airlocks/AirlockOpen.ogg"], ["machines/airlock.ogg"], "sound/machines/airlock/airlock.ogg", "Byte-identical."),
    ("Airlock closes", "same", ["World/Airlocks/AirlockClose.ogg"], ["machines/airlockclose.ogg"], "sound/machines/airlock/airlockclose.ogg", "Byte-identical."),
    ("Airlock denies access", "same", ["World/Airlocks/AirlockDeny.ogg"], ["machines/deniedbeep.ogg"], "sound/machines/beep/deniedbeep.ogg", "SS14's airlock_deny is tg's deniedbeep."),
    ("Bolts drop", "same", ["World/Airlocks/BoltsDown.ogg"], ["machines/boltsdown.ogg"], "sound/machines/airlock/boltsdown.ogg", ""),
    ("Bolts lift", "same", ["World/Airlocks/BoltsUp.ogg"], ["machines/boltsup.ogg"], "sound/machines/airlock/boltsup.ogg", ""),
    ("Airlock forced with a crowbar", "same", ["World/Airlocks/AirlockForced.ogg"], ["machines/airlockforced.ogg"], "sound/machines/airlock/airlockforced.ogg", ""),
    ("External airlock opens / closes", "swap", ["World/Airlocks/ExternalAirlockOpen.ogg", "World/Airlocks/ExternalAirlockClose.ogg"], ["machines/airlock.ogg", "machines/airlockclose.ogg"], "/obj/machinery/door/airlock/external uses the normal airlock pair", "Optional: SS14 has its own external pair, /tg/ doesn't."),
    ("Wall light switch", "swap", ["Furniture/Machines/LightSwitch.ogg"], ["weapons/magin.ogg", "weapons/magout.ogg"], "lightswitch.dm: sound_on magin, sound_off magout, vol 40", "On = magin, off = magout."),
    ("Flashlight on / off", "swap", ["Items/Functional/FlashlightOn.wav", "Items/Functional/FlashlightOff.wav"], ["weapons/magin.ogg", "weapons/magout.ogg"], "flashlight.dm: sound_on magin, sound_off magout", ""),
    ("Light bulb breaks", "swap", rng("World/Destruction/GlassBreak{}.ogg", 1, 4), ["effects/glasshit.ogg"], "light.dm break(): glass/glasshit.ogg", ""),
    ("Bulb seated / pulled", "keep", ["Furniture/Machines/LightSwitch.ogg"], [], "silent in /tg/", ""),
]
D["Machines & engineering"] = [
    ("Vending machine dispenses", "notinpack", ["Furniture/Machines/Vendors/VendingMachine.wav"], [], "sound/machines/machine_vend.ogg", "machine_vend.ogg is not in our /tg/ clip set."),
    ("Vending machine out of stock", "swap", ["Items/Cosmetic/BikeHorn.ogg"], ["machines/buzz-sigh.ogg", "machines/deniedbeep.ogg"], "/tg/ is silent (speech line only)", "SS3D honks the bike horn. /tg/ plays nothing; the two clips on the right are optional stand-ins.", "silent"),
    ("Fuel generator running", "swap", ["Furniture/Machines/Engineering/FuelPowerGenerator.ogg"], ["machines/generator/generator_start.ogg", "machines/generator/generator_mid1.ogg", "machines/generator/generator_mid2.ogg", "machines/generator/generator_mid3.ogg", "machines/generator/generator_end.ogg"], "/datum/looping_sound/generator (PACMAN)", "/tg/ = start, random mid loops, end."),
    ("Gas pump / vent / scrubber hum", "keep", ["Furniture/Machines/Atmospherics/GasPump.ogg", "Furniture/Machines/Atmospherics/GasVent.ogg", "Furniture/Machines/Atmospherics/PortableScrubber.ogg"], [], "/tg/ machines don't hum", ""),
    ("APC / SMES hum", "keep", ["World/Ambience/Power/PowerHum.wav", "Furniture/Machines/Engineering/Machinery2.wav"], [], "no /tg/ equivalent", ""),
    ("Air alarm", "keep", ["World/Ambience/Alarms/AirAlarm.ogg", "World/Ambience/Alarms/Alarm 1.wav"], [], "air alarms are silent in /tg/; the fire alarm loops fire_alarm1-4 (not in our set)", "Alarm 1 is the old SS3D-Art clip it replaced."),
    ("Maintenance panel (screwdriver)", "same", ["Items/Weapons/Explosive/SS14/NukePanel.ogg"], ["items/screwdriver.ogg", "items/screwdriver2.ogg"], "screwdriver usesound = list(screwdriver, screwdriver2)", "Same clip; /tg/ also picks screwdriver2 at random.", ["ss3d/Items/Weapons/Explosive/SS14/NukePanel.ogg", "tg/items/screwdriver2.ogg"]),
    ("Wire cut", "same", ["Items/Weapons/Explosive/SS14/NukeWireCut.ogg"], ["items/wirecutter.ogg"], "wirecutters usesound", ""),
    ("Wire pulse", "swap", ["UI/Health/Beep1.ogg"], ["weapons/empty.ogg"], "multitool usesound = weapons/empty.ogg", ""),
    ("Wire mend", "add", [], ["items/wirecutter.ogg"], "_wires.dm: tool.play_tool_sound", "Silent in SS3D."),
    ("Electrocution", "same", rng("World/Electricity/Sparks{}.ogg", 1, 4), rng("effects/sparks{}.ogg", 1, 4), "/datum/sound_effect/sparks", ""),
    ("Defibrillator", "add", [], ["machines/defib_charge.ogg", "machines/defib_ready.ogg", "machines/defib_zap.ogg", "machines/defib_success.ogg", "machines/defib_failed.ogg"], "defib.dm", "Silent in SS3D."),
    ("Gravity turns on / off (gravity generator)", "same", ["Furniture/Machines/Engineering/TG/GravityAlert.ogg"], ["effects/alert.ogg"], "gravitygenerator.dm shake_everyone(): alert.ogg to every mob on the level, with a screen shake", "Heard by everyone on the station, not placed at the generator."),
    ("Gravity generator charging pulse", "same", ["Furniture/Machines/Engineering/TG/GravityPulse.ogg"], ["effects/empulse.ogg"], "gravitygenerator.dm process(): empulse.ogg at the generator, 75% of the time every 4% of charge", "Plays while it charges or discharges."),
    ("Gravity generator running hum", "same", ["Furniture/Machines/Engineering/TG/GravityGeneratorStart.ogg", "Furniture/Machines/Engineering/TG/GravityGeneratorMid.ogg", "Furniture/Machines/Engineering/TG/GravityGeneratorEnd.ogg"], ["machines/gravgen/grav_gen_start.ogg", "machines/gravgen/grav_gen_mid1.ogg", "machines/gravgen/grav_gen_end.ogg"], "/datum/looping_sound/gravgen: start, mid1 every 2.4 s, end; volume 70, range +8", "Plays while it holds gravity. Taken from current /tg/ (not in the old pack)."),
]
D["Melee & bodies"] = [
    ("Fist hits a body", "swap", ["Entities/Humanoid/Combat/Punch1.ogg", "Entities/Humanoid/Combat/Punch2.ogg", "Entities/Humanoid/Combat/GenHit1.ogg", "Entities/Humanoid/Combat/WeakHit1.ogg"], rng("weapons/punch{}.ogg", 1, 4), "/datum/sound_effect/punch", "SS3D plays this one set for every brute hit."),
    ("Blunt item hits (crowbar)", "swap", ["Entities/Humanoid/Combat/GenHit1.ogg"], rng("weapons/genhit{}.ogg", 1, 3), "item hitsound default /datum/sound_effect/swing_hit", ""),
    ("Blade hits (hatchet, kitchen knife)", "swap", ["Entities/Humanoid/Combat/GenHit1.ogg"], ["weapons/bladeslice.ogg"], "knives.dm hitsound = bladeslice", ""),
    ("Stun baton stuns", "swap", ["Entities/Humanoid/Combat/GenHit1.ogg"], ["weapons/egloves.ogg"], "baton/security on_stun_sound = egloves", ""),
    ("Melee swing misses", "add", [], ["weapons/punchmiss.ogg"], "punchmiss.ogg", "Silent in SS3D."),
    ("Body falls (knockdown)", "add", [], rng("effects/bodyfall{}.ogg", 1, 4), "/turf/handle_fall: /datum/sound_effect/bodyfall", "Silent in SS3D."),
    ("Help up", "add", [], ["weapons/thudswoosh.ogg"], "carbon_defense.dm help_shake_act", "Silent in SS3D."),
    ("Pain scream", "swap", ["Entities/Humanoids/Human/Vocal/Scream/MaleScream1.wav"], rng("voice/human/malescream_{}.ogg", 1, 5) + rng("voice/human/femalescream_{}.ogg", 1, 5), "species get_scream_sound", ""),
    ("Gasp", "notinpack", ["Entities/Humanoids/Human/Vocal/Choke&Gasp/MaleGasp1.mp3"], [], "sound/mobs/humanoids/human/gasp/gasp_male1-2, gasp_female1-3", "Not in our /tg/ clip set."),
    ("Choke", "keep", rng("Entities/Humanoids/Human/Vocal/Choke&Gasp/Choke{}.wav", 1, 3), [], "choke emote is silent in /tg/", ""),
    ("Blood / wet hit", "keep", ["World/Fluids/Blood1.ogg", "World/Fluids/Splat.ogg"], ["effects/splat.ogg"], "/tg/ splat.ogg for reference", ""),
    ("Body bursts (gib)", "same", ["Entities/Humanoid/TG/BlobAttack.ogg"], ["effects/blob/blobattack.ogg"], "gibspawner.dm: sound_to_play, 50 for a human", ""),
    ("Step on gibs", "same", ["Entities/Humanoid/TG/GibStep.ogg"], ["effects/footstep/gib_step.ogg"], "/datum/element/squish_sound on /obj/effect/decal/cleanable/blood/gibs", "Plays over the footfall: guts, organs, chunks of meat and pools of blood."),
    ("Crit heartbeat", "swap", ["Entities/Humanoid/Personal/Heartbeat.wav"], ["health/slowbeat.ogg", "health/fastbeat.ogg"], "_heart.dm: soft crit slowbeat, hard crit fastbeat (looped)", ""),
    ("Breathing loops", "keep", ["Entities/Humanoid/Personal/Breathing.wav", "Entities/Humanoid/Personal/HeavyBreathing.wav"], [], "none (internals_breathing1-8, not in our set)", ""),
    ("Internals on", "notinpack", ["Entities/Humanoid/Personal/Internals.ogg"], [], "sound/items/internals/internals_on.ogg / internals_off.ogg", "Not in our /tg/ clip set."),
    ("Magboots toggle", "keep", ["World/Collisions/MetalHit1.wav"], [], "toggle silent; steps become rigstep_chonk (not in our set)", "SS3D pitches this down."),
    ("Slip", "same", ["Entities/Humanoid/Footsteps/Slip.ogg"], ["misc/slip.ogg"], "sound/misc/slip.ogg", ""),
    ("Banana peel squish (careful step)", "keep", ["World/Fluids/Splat.ogg"], [], "silent in /tg/", ""),
    ("Bike horn", "same", ["Items/Cosmetic/BikeHorn.ogg"], ["items/bikehorn.ogg"], "", ""),
]
D["Footsteps"] = [
    ("Footsteps", "swap", ["Entities/Humanoid/Footsteps/Socks.mp3", "Entities/Humanoid/Footsteps/Shoes.mp3", "Entities/Humanoid/Footsteps/Boots.mp3"], [], "__DEFINES/footsteps.dm", "SS3D loops one recording per footwear. /tg/ plays one random clip per step, chosen by floor type (below)."),
    ("Steps: station floor tile", "swap", [], rng("effects/footstep/floor{}.ogg", 1, 5), "FOOTSTEP_FLOOR (vol 75)", ""),
    ("Steps: plating", "swap", [], rng("effects/footstep/plating{}.ogg", 1, 5), "FOOTSTEP_PLATING", ""),
    ("Steps: carpet", "swap", [], rng("effects/footstep/carpet{}.ogg", 1, 5), "FOOTSTEP_CARPET", ""),
    ("Steps: wood", "swap", [], rng("effects/footstep/wood{}.ogg", 1, 5), "FOOTSTEP_WOOD", ""),
    ("Steps: catwalk", "swap", [], rng("effects/footstep/catwalk{}.ogg", 1, 5), "FOOTSTEP_CATWALK", ""),
    ("Steps: barefoot (hard floor)", "swap", [], rng("effects/footstep/hardbarefoot{}.ogg", 1, 5), "FOOTSTEP_HARD_BAREFOOT", ""),
]
D["Guns"] = [
    ("Rifle fires (M4)", "notinpack", ["Items/Weapons/Firearms/SS14/Rifle.ogg", "Items/Weapons/Firearms/SS14/Rifle2.ogg"], ["weapons/gunshot2.ogg", "weapons/gunshot3.ogg", "weapons/gunshot4.ogg"], "sound/items/weapons/gun/rifle/shot.ogg (not in our set)", "The right column holds older /tg/ gunshots from our set: candidates only, not verified as the rifle's.", "none"),
    ("SMG fires (C-20r)", "swap", ["Items/Weapons/Firearms/SS14/C20RFire.ogg"], ["weapons/gunshot_smg.ogg"], "gun/smg/shot.ogg (old: gunshot_smg)", ""),
    ("Pistol fires (Stechkin, service pistol)", "swap", ["Items/Weapons/Firearms/SS14/PistolFire.ogg", "Items/Weapons/Firearms/SS14/Mk58Fire.ogg"], ["weapons/gunshot.ogg"], "gun/pistol/shot.ogg (old: gunshot)", ""),
    ("Magazine out", "swap", ["Items/Weapons/Firearms/SS14/LtRifleMagOut.ogg", "Items/Weapons/Firearms/SS14/SmgMagOut.ogg", "Items/Weapons/Firearms/SS14/PistolMagOut.ogg"], ["weapons/gun_magazine_remove_full.ogg"] + rng("weapons/gun_magazine_remove_empty_{}.ogg", 1, 4), "eject_sound / eject_empty_sound", ""),
    ("Magazine in", "swap", ["Items/Weapons/Firearms/SS14/LtRifleMagIn.ogg", "Items/Weapons/Firearms/SS14/SmgMagIn.ogg", "Items/Weapons/Firearms/SS14/PistolMagIn.ogg"], rng("weapons/gun_magazine_insert_full_{}.ogg", 1, 5), "load_sound", ""),
    ("Rack / chamber", "swap", ["Items/Weapons/Firearms/SS14/LtRifleCock.ogg", "Items/Weapons/Firearms/SS14/SmgCock.ogg", "Items/Weapons/Firearms/SS14/PistolCock.ogg"], ["weapons/gun_chamber_round.ogg"] + rng("weapons/gun_slide_lock_{}.ogg", 1, 5), "rack_sound / lock_back_sound", ""),
    ("Dry fire", "same", ["Items/Weapons/Firearms/SS14/Empty.ogg"], ["weapons/gun_dry_fire.ogg"], "dry_fire_sound", ""),
    ("Ricochet", "same", rng("Items/Weapons/Firearms/SS14/Ric{}.ogg", 1, 5), rng("weapons/effects/ric{}.ogg", 1, 5), "/datum/sound_effect/ricochet", ""),
    ("Bullet hits a body", "swap", ["Entities/Humanoid/Combat/Punch1.ogg"], ["weapons/pierce.ogg"], "projectile hitsound default pierce.ogg", "SS3D uses the generic flesh set."),
    ("Bullet hits a wall", "keep", ["Items/Weapons/Firearms/SS14/BulletHit.ogg"], [], "no hit sound on walls unless it ricochets", ""),
    ("Laser fires", "swap", ["Items/Weapons/Energy/SS14/LaserFire.ogg"], ["weapons/laser.ogg"], "laser.dm fire_sound", ""),
    ("Ion rifle fires", "swap", ["Items/Weapons/Energy/SS14/IonFire.ogg"], ["weapons/ionrifle.ogg"], "special.dm fire_sound", ""),
    ("Taser fires", "same", ["Items/Weapons/Energy/SS14/TaserFire.ogg"], ["weapons/taser2.ogg", "weapons/taser.ogg"], "stun.dm", ""),
    ("Energy shot hits a wall", "swap", ["Items/Weapons/Energy/SS14/EnergyHit1.ogg", "Items/Weapons/Energy/SS14/EnergyHit2.ogg"], ["weapons/effects/searwall.ogg"], "beams.dm hitsound_wall", ""),
    ("Energy shot hits a body", "swap", ["Items/Weapons/Energy/SS14/EnergyFleshHit1.ogg", "Items/Weapons/Energy/SS14/EnergyFleshHit2.ogg"], ["weapons/sear.ogg", "weapons/taserhit.ogg"], "laser: sear; taser: taserhit", ""),
    ("Energy gun empty / reload", "swap", ["Items/Weapons/Energy/SS14/EnergyReady.ogg"], ["weapons/empty.ogg"], "", ""),
    ("Flamethrower", "keep", ["Items/Weapons/Flamethrower/FlameJet.ogg"], ["items/welderactivate.ogg", "items/welderdeactivate.ogg"], "flamethrower.dm acti_sound / deac_sound", "Keep the jet loop and add the /tg/ ignite/off clicks.", "all"),
]
D["Explosives & destruction"] = [
    ("Explosion (near)", "swap", rng("World/Destruction/Explosion{}.ogg", 1, 6), rng("effects/explosion{}.ogg", 1, 3), "/datum/sound_effect/explosion", ""),
    ("Small explosion (minibomb)", "keep", ["Items/Weapons/Explosive/SS14/MinibombExplosion.ogg", "World/Destruction/ExplosionSmall2.ogg", "World/Destruction/ExplosionSmall3.ogg"], [], "/tg/ has no small tier", ""),
    ("Explosion (far)", "swap", ["World/Destruction/ExplosionFar.ogg", "World/Destruction/ExplosionSmallFar.ogg"], ["effects/explosionfar.ogg"], "explosions.dm far_sound", ""),
    ("Explosion (distant echo)", "add", [], ["effects/explosion_distant.ogg"], "explosions.dm echo_sound", "No echo tier in SS3D."),
    ("Window hit", "swap", ["World/Destruction/GlassSmack.ogg", "World/Destruction/GlassCrack1.ogg", "World/Destruction/GlassCrack2.ogg"], ["effects/glasshit.ogg", "effects/glassknock.ogg"], "window.dm hit_sound / knock_sound", ""),
    ("Window cracking", "swap", ["World/Destruction/GlassCrack3.ogg", "World/Destruction/GlassCrack4.ogg"], ["effects/glasshit.ogg"], "", ""),
    ("Window shatters", "swap", rng("World/Destruction/WindowShatter{}.ogg", 1, 3), rng("effects/glassbr{}.ogg", 1, 3), "/datum/sound_effect/shatter", ""),
    ("Grille hit", "wire", ["World/Collisions/GrilleHit.ogg"], ["effects/grillehit.ogg"], "grille.dm", "Registered in SS3D but never played."),
    ("Wall hit", "swap", ["World/Collisions/MetalHit1.wav", "World/Collisions/MetalHit2.ogg"] + rng("World/Collisions/Metal Thin/Medium Hit Metal Thin{}.wav", 1, 4), ["weapons/genhit.ogg", "effects/bang.ogg"], "walls.dm: genhit (attacked), bang", "", ["tg/weapons/genhit.ogg"]),
    ("Wall strains (cracked)", "keep", rng("World/Destruction/MetalScrape{}.ogg", 1, 3), [], "", ""),
    ("Wall destroyed", "swap", rng("World/Destruction/MetalBreak{}.ogg", 1, 5) + ["World/Destruction/MetalCrunch.ogg"], ["effects/meteorimpact.ogg", "items/welder.ogg"], "walls.dm: break_sound welder; meteorimpact on heavy hits", "Optional. The SS3D clips are CC-BY-NC."),
    ("Wreckage lands", "keep", rng("World/Destruction/MetalThud{}.ogg", 1, 3), [], "", ""),
    ("Wood hit", "same", ["World/Collisions/WoodHit1.ogg", "World/Collisions/Wood/Medium Hit Wood1.wav", "World/Collisions/Wood/Light Hit Wood1.wav", "World/Collisions/Wood/Light Hit Wood2.wav"], ["effects/woodhit.ogg"], "", "WoodHit1 is the /tg/ clip."),
    ("Wood breaks", "keep", ["World/Destruction/WoodDestroy1.ogg", "World/Destruction/WoodDestroy2.ogg", "World/Destruction/WoodDestroy3.ogg", "World/Destruction/WoodDestroyHeavy1.ogg"], [], "", ""),
    ("Nuke: disk inserted", "swap", ["Items/Weapons/Explosive/SS14/NukeDiskInsert.ogg"], ["machines/terminal_insert_disc.ogg"], "nuclearbomb: terminal_insert_disc", ""),
    ("Nuke: countdown tick", "swap", ["Items/Weapons/Explosive/SS14/NukeTick.ogg"], ["items/timer.ogg"], "nuclearbomb: items/timer.ogg", ""),
    ("Nuke: keypad confirm", "same", ["Items/Weapons/Explosive/SS14/NukeArmBeep.ogg"], [], "machines/nuke/confirm_beep.ogg (not in our set)", "SS14's copy of the /tg/ clip."),
    ("Nuke: armed sting", "same", ["Items/Weapons/Explosive/SS14/NukeArmed.ogg"], ["misc/notice1.ogg"], "", ""),
    ("Nuke: disarmed sting", "same", ["Items/Weapons/Explosive/SS14/NukeDisarmed.ogg"], ["misc/notice2.ogg"], "", ""),
    ("Nuke: final alarm", "same", ["Items/Weapons/Explosive/SS14/NukeAlarm.ogg"], ["machines/alarm.ogg"], "announcer/alarm/nuke_alarm.ogg", ""),
    ("Nuke detonation", "add", [], ["effects/explosion_distant.ogg"], "nuke cinematic", "SS3D plays only the announcement chime."),
    ("Syndicate bomb tick", "swap", ["Items/Weapons/Explosive/SS14/NukeTick.ogg"], ["items/timer.ogg"], "syndicatebomb beepsound = items/timer.ogg", ""),
    ("Syndicate bomb bolted down", "same", ["Items/Weapons/Explosive/SS14/WrenchRatchet.ogg"], ["items/ratchet.ogg"], "", ""),
    ("Bomb arrives at its beacon", "same", ["Items/Weapons/Explosive/SS14/BeaconArrival.ogg"], ["magic/teleport_app.ogg"], "", ""),
    ("Charge / minibomb armed", "keep", ["Items/Weapons/Explosive/SS14/ExplosiveCountdown.ogg", "Items/Weapons/Explosive/SS14/ChargeCountdown.ogg", "Items/Weapons/Explosive/SS14/C4Defused.ogg"], ["weapons/armbomb.ogg"], "grenade_arm_sound = armbomb", "Keep the countdown and add armbomb on arming.", "all"),
]
D["Construction & tools"] = [
    ("Welder step (repair, weld, cut, dismantle)", "swap", ["World/Collisions/MetalHit1.wav", "World/Collisions/MetalHit2.ogg"], ["items/welder.ogg", "items/welder2.ogg"], "welder usesound", "SS3D ticks these quietly at pitch 1.6."),
    ("Crowbar step (pry tile, pull plate, lift pane)", "swap", rng("World/Destruction/MetalScrape{}.ogg", 1, 3), ["items/crowbar.ogg"], "crowbar usesound", ""),
    ("Sheet / tile / pane placed", "add", [], ["items/deconstruct.ogg"], "stack placement: items/deconstruct.ogg", "Silent in SS3D."),
    ("Crowbar a supply crate open", "add", [], ["items/crowbar.ogg"], "crowbar usesound", "Silent in SS3D."),
]
D["Items & containers"] = [
    ("Put in / take out of a backpack", "add", [], rng("effects/rustle{}.ogg", 1, 5), "storage rustle_sound", "Silent in SS3D."),
    ("Pick up / drop / equip", "notinpack", [], [], "per-item sound/items/handling/* (not in our set)", "SS3D has only landing sounds (below)."),
    ("Item lands: thin metal", "keep", ["World/Collisions/Metal Thin/Dropping Metal Thin{}.wav".format(i) for i in (1, 2, 3, 4, 5, 8, 9, 10)], [], "", ""),
    ("Item lands: heavy metal", "keep", rng("World/Collisions/Metal Thick/Dropping Metal Thick{}.wav", 1, 2), [], "", ""),
    ("Item lands: can", "keep", rng("World/Collisions/Can{}.mp3", 1, 4), [], "", ""),
    ("Item lands: wood", "keep", rng("World/Collisions/Wood/Dropping Wood{}.wav", 1, 3), [], "", ""),
    ("Item lands: plastic", "keep", rng("World/Collisions/Plastic/Dropping Plastic{}.wav", 1, 5), [], "", ""),
    ("Item lands: glass", "keep", ["World/Collisions/Tap.ogg", "World/Destruction/GlassSmack.ogg"], ["weapons/tap.ogg"], "", ""),
    ("Tray hit", "wire", ["World/Collisions/TrayHit1.ogg", "World/Collisions/TrayHit2.ogg"], ["items/trayhit1.ogg", "items/trayhit2.ogg"], "", "Identical clips, registered but never played."),
    ("Locker open / close", "notinpack", [], ["machines/click.ogg"], "closet_open / closet_close (not in our set)", "machines/click.ogg is the older /tg/ locker sound."),
    ("Locker / crate lock toggle", "notinpack", [], ["machines/locktoggle.ogg"], "closet_lock / closet_unlock (not in our set)", "locktoggle is the older /tg/ clip."),
    ("Disposal flush", "add", [], ["machines/disposalflush.ogg"], "", "Silent in SS3D."),
]
D["Consoles & comms"] = [
    ("Open a console", "add", [], ["machines/terminal_on.ogg", "machines/terminal_off.ogg"], "computer terminal_on / terminal_off", "Silent in SS3D."),
    ("Console button presses", "add", [], rng("machines/terminal_button0{}.ogg", 1, 8), "/datum/sound_effect/terminal_type", "Silent in SS3D."),
    ("ID refused", "add", [], ["machines/deniedbeep.ogg", "machines/terminal_prompt_deny.ogg"], "", "Silent in SS3D."),
    ("Cargo: approve / deny / arrive / click", "add", [], ["machines/synth_yes.ogg", "machines/buzz-sigh.ogg", "machines/ping.ogg", "machines/click.ogg"], "modules/cargo", "Silent in SS3D."),
    ("APC breaker toggle", "add", [], ["machines/click.ogg"], "", "Silent in SS3D."),
    ("Announcement chime", "keep", ["UI/Comms/Announce.ogg"], ["misc/announce.ogg"], "", "SS3D's is a cut /tg/ clip."),
    ("Round-start welcome", "same", ["UI/Comms/Welcome.ogg"], ["ai/welcome.ogg"], "", ""),
    ("Nuclear operatives briefing", "same", ["UI/Comms/NukeOpsStart.ogg"], ["ambience/antag/ops.ogg"], "", ""),
    ("Admin message (bwoink)", "same", ["UI/Comms/AdminHelp.ogg"], ["effects/adminhelp.ogg"], "", ""),
    ("HUD alert ding", "keep", ["UI/Health/Beep1.ogg"], [], "/tg/ has no alert sound", ""),
]
D["Ambience"] = [
    ("Station (generic)", "same", ["World/Ambience/Station/StationAmbience{}.ogg".format(i) for i in (1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15)] + ["World/Ambience/Station/ShipAmbience.ogg"], ["ambience/ambigen{}.ogg".format(i) for i in (1, 3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 14)] + ["ambience/shipambience.ogg"], "generic_ambience", "/tg/ drops ambigen12 and 15."),
    ("Engineering", "add", ["World/Ambience/Engineering/AmbiTech{}.ogg".format(i) for i in (1, 2, 3)] + ["World/Ambience/Engineering/AmbiAtmos1.ogg", "World/Ambience/Engineering/AmbiAtmos2.ogg"], rng("ambience/ambisin{}.ogg", 1, 4), "engi_ambience", "The right column lists only the four /tg/ adds.", "all"),
    ("Maintenance", "same", rng("World/Ambience/Maintenance/AmbiMaint{}.ogg", 1, 5) + ["World/Ambience/Maintenance/MaintAmbience.ogg"], ["ambience/ambimaint.ogg"], "maint_ambience (ambimaint6-12, iss1-4 not in our set)", ""),
    ("Medical", "same", ["World/Ambience/Medical/AmbiNice.ogg"], ["ambience/ambinice.ogg"], "medical_ambience", ""),
    ("Morgue", "add", ["World/Ambience/Morgue/AmbiMo1.ogg", "World/Ambience/Morgue/AmbiMo2.ogg"], ["ambience/ambimystery.ogg", "ambience/ambiodd.ogg", "ambience/ambiruin6.ogg", "ambience/ambiruin7.ogg"], "spooky_ambience", "The right column lists only the /tg/ adds.", "all"),
    ("Space", "wire", rng("World/Ambience/Space/SpaceAmbience{}.ogg", 1, 3), ["ambience/ambispace.ogg", "ambience/ambispace2.ogg"], "space_ambience (ambispace3-6 not in our set)", "Registered in SS3D but not wired."),
    ("Air & wind", "keep", ["World/Ambience/Air/AirStagnant.ogg", "World/Ambience/Air/WindLight.wav", "World/Ambience/Air/WindHeavy.wav", "World/Ambience/Air/WindViolent.wav"], ["effects/space_wind.ogg"], "", "AirStagnant is /tg/'s ambiatm1."),
]

DEFAULT_REC = {"same": "ss3d", "swap": "tg", "add": "tg", "wire": "ss3d", "keep": "ss3d", "notinpack": "none", "unused": "none"}


def slug(t):
    return re.sub(r"[^a-z0-9]+", "-", t.lower()).strip("-")


def find_ffmpeg(arg):
    for c in (arg, os.environ.get("FFMPEG"), shutil.which("ffmpeg")):
        if c and os.path.exists(c):
            return c
    return None


def analyse(ffmpeg, path, n=64):
    """Waveform peaks (0..1, n bars) and duration in seconds, or (None, None) without ffmpeg."""
    if not ffmpeg:
        return None, None
    r = subprocess.run([ffmpeg, "-v", "quiet", "-i", path, "-ac", "1", "-ar", "8000", "-f", "s16le", "-"], capture_output=True)
    x = array.array("h")
    x.frombytes(r.stdout[: len(r.stdout) // 2 * 2])
    if len(x) < n:
        return None, None
    step = len(x) / n
    peaks = []
    for i in range(n):
        chunk = x[int(i * step): int((i + 1) * step)]
        peaks.append(max(max(chunk), -min(chunk)))
    top = max(peaks) or 1
    return [round(v / top, 3) for v in peaks], round(len(x) / 8000, 2)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--pack", default=os.environ.get("SS3D_TG_SOUND_PACK"), help="a /tg/station sound/ folder to copy missing /tg/ clips from")
    ap.add_argument("--ffmpeg", help="path to ffmpeg, for waveforms")
    args = ap.parse_args()
    ffmpeg = find_ffmpeg(args.ffmpeg)
    meta, missing, imported = {}, [], []

    def take(side, rel):
        key = f"{side}/{rel}"
        if key in meta or key in missing:
            return
        path = os.path.join(REPO, ROOTS[side], rel)
        if not os.path.exists(path) and side == "tg" and args.pack and os.path.exists(os.path.join(args.pack, rel)):
            os.makedirs(os.path.dirname(path), exist_ok=True)
            shutil.copyfile(os.path.join(args.pack, rel), path)
            imported.append(rel)
        if not os.path.exists(path):
            missing.append(key)
            return
        peaks, dur = analyse(ffmpeg, path)
        meta[key] = {"p": peaks, "d": dur}

    def resolve_rec(rec, ss, tg):
        if isinstance(rec, list):
            return [k for k in rec if k in meta] or None
        if rec == "silent":
            return "silent"
        keys = {"ss3d": ["ss3d/" + x for x in ss], "tg": ["tg/" + x for x in tg]}
        keys["all"] = keys["ss3d"] + keys["tg"]
        return [k for k in keys.get(rec, []) if k in meta] or None

    used_ss3d, rows_by_id, sections = set(), {}, []
    for cat, rows in D.items():
        out_rows = []
        for ev, st, ss, tg, ref, note, *extra in rows:
            for r in ss:
                take("ss3d", r)
                used_ss3d.add(r)
            for r in tg:
                take("tg", r)
            rid = slug(cat) + "/" + slug(ev)
            assert rid not in rows_by_id, f"duplicate row id {rid}"
            row = {"id": rid, "e": ev, "s": st, "a": ss, "b": tg, "r": ref, "n": note,
                   "rec": resolve_rec(extra[0] if extra else DEFAULT_REC[st], ss, tg), "cat": cat}
            rows_by_id[rid] = row
            out_rows.append(row)
        sections.append({"c": cat, "rows": out_rows})

    # Every other SS3D clip (music aside), so the whole library is audible.
    sound_dir = os.path.join(REPO, ROOTS["ss3d"])
    rest = sorted(
        os.path.relpath(os.path.join(root, f), sound_dir).replace("\\", "/")
        for root, _, files in os.walk(sound_dir) for f in files if not f.endswith((".meta", ".md")))
    rest = [r for r in rest if r not in used_ss3d and not r.startswith("World/Music/")]
    other = []
    for r in rest:
        take("ss3d", r)
        row = {"id": "other/" + r, "e": r.rsplit("/", 1)[-1], "s": "unused", "a": [r], "b": [], "r": "",
               "n": r.rsplit("/", 1)[0], "rec": None, "cat": "Other SS3D clips"}
        rows_by_id[row["id"]] = row
        other.append(row)
    if other:
        sections.append({"c": "Other SS3D clips", "rows": other})

    saved = canonical_choices(rows_by_id)
    for sec in sections:
        for row in sec["rows"]:
            del row["cat"]
    data = {"sections": sections, "meta": meta, "saved": saved, "roots": ROOTS,
            "web": {side: os.path.relpath(os.path.join(REPO, root), HERE).replace("\\", "/") + "/" for side, root in ROOTS.items()}}
    tpl = open(os.path.join(HERE, "template.html"), encoding="utf-8").read()
    with open(os.path.join(HERE, "index.html"), "w", encoding="utf-8", newline="\n") as f:
        f.write(tpl.replace("/*__DATA__*/null", json.dumps(data, separators=(",", ":"), ensure_ascii=False)))

    print(f"{len(meta)} clips, {len(rows_by_id)} rows, {len((saved or {}).get('events', {}))} saved choices"
          + ("" if ffmpeg else " (no ffmpeg: no waveforms)"))
    if imported:
        print(f"copied {len(imported)} /tg/ clips into Tools/sound-bible/tgstation/sound/")
    if missing:
        print("missing (shown greyed out):\n  " + "\n  ".join(missing))


def canonical_choices(rows_by_id):
    """Loads sfx-choices.json, drops ids and clips the rows no longer have, and rewrites it as the page saves it."""
    path = os.path.join(HERE, "sfx-choices.json")
    if not os.path.exists(path):
        return None
    raw = json.load(open(path, encoding="utf-8"))
    events, dropped = {}, []
    for rid, row in rows_by_id.items():
        ev = raw.get("events", {}).get(rid)
        if not ev:
            continue
        silent = ev.get("choice") == "silent" or ev.get("silent")
        offered = {"ss3d/" + x for x in row["a"]} | {"tg/" + x for x in row["b"]}
        keys = []
        for c in ev.get("clips", []):
            key = c if isinstance(c, str) else c.get("key")
            (keys if key in offered else dropped).append(key)
        note = ev.get("note", "")
        if not keys and not silent and not note:
            continue
        clips = [] if silent else [{
            "key": k, "side": k.split("/", 1)[0], "path": k.split("/", 1)[1],
            "source": ROOTS[k.split("/", 1)[0]] + k.split("/", 1)[1],
            "current": k.startswith("ss3d/") and k.split("/", 1)[1] in row["a"]} for k in keys]
        events[rid] = {"category": row["cat"], "event": row["e"], "status": row["s"],
                       "choice": "silent" if silent else "clips" if keys else "undecided",
                       "clips": clips, "note": note, "tg_ref": row["r"]}
    for rid in raw.get("events", {}):
        if rid not in rows_by_id:
            dropped.append(rid)
    if dropped:
        print("sfx-choices.json: dropped entries the rows no longer offer:\n  " + "\n  ".join(dropped), file=sys.stderr)
    out = {"format": "ss3d-sound-bible/choices", "version": 1, "updated": raw.get("updated"),
           "summary": {"events": len(rows_by_id), "decided": sum(1 for e in events.values() if e["choice"] != "undecided")},
           "roots": ROOTS, "events": events}
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(out, indent=2, ensure_ascii=False) + "\n")
    return out


if __name__ == "__main__":
    main()
