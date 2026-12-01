> Purpose: the minimum set of player interactions a Nuclear Operatives round should have, from /tg/station as the default gameplay spec and SS14 as the source for item lists, crossed against what SS3D has and what art exists
> Status: draft — tiers reviewed by the owner 2026-11-18; the **Gate** column is an agent proposal (2026-11-30) awaiting the owner
> Owner sign-off: —
> Scope: Nuke Ops round, operatives and the five MVP1 crew jobs, plus the universal verbs both sides use
> Sources: /tg/station `tgstation/tgstation` at `44f537bd` (2026-12-01), every row re-checked. SS14 `space-wizards/space-station-14` at `466d113` (2026-11-18): `Resources/Prototypes`, `Resources/ServerInfo/Guidebook`, `Resources/Locale/en-US`. SS3D audit of `develop` as of `5e7bb867d`; rows updated for PRs merged through `c5e48c62d` (2026-11-30).

# Expected content: Nuclear Operatives

This is the backlog the milestones draw from: the gap between what SS3D does today and what a Nuke Ops round needs, broken down by gate. A gate doc says *when* something has to work. This catalog says *what players expect to be able to do*, so that agents can pick work that serves the round without the owner specifying each item. A row that isn't `done` and is assigned to the current gate is a candidate for the next piece of work. Anything outside this catalog is dilution unless the owner says otherwise.

**How to read a row**

- **Tier.** `must`: the round feels broken or not like SS13/SS14 without it. `expected`: players notice it's missing in their first round or two. `later`: nice to have. The tiers are proposed from SS14 and await the owner's review.
- **Gate.** When the row is needed; see [Gates](#gates). `—` means the row is done or dropped. **Assigning a gate is the owner's call**; an agent proposes, as for any change to a finish line. The tier says what players expect; the gate says when it's needed.
- **SS3D.** `done` means the code path exists. `partial` means the verb exists with a gap, named in the note. `missing` means there's no code for it.
- **Art.** `in game` means a prefab already uses it. `SS3D-Art` means the model is in [art-available-for-import.json](../art-available-for-import.json) or elsewhere in the SS3D-Art repo. `Drive` means it's in the Google Drive export (`SS3D-Art-main/Pulled from Google Drive/`), which the art index doesn't cover. `recolour: <item> (from <model>)` is a texture-only job on an existing model, and `none: <item>` names art that has to be made. `—` means none is needed. The generated [art wishlist](../art-wishlist.md) (`Tools/generate_art_wishlist.py`) collects the `none:` and `recolour:` items, and lists the `SS3D-Art` and `Drive` models that still need importing.
- **/tg/.** A code path relative to the tgstation repo, with the type or proc. Where a row needs an SS14 item list or number, the Note names it.
- **Default spec.** /tg/station decides how a row plays, and SS14 supplies the item lists and numbers /tg/ leaves open (owner, 2026-12-01; rows were sourced from SS14 before that, and a row where /tg/ plays differently is open for the owner). Both apply unless a row is marked **⚑**. A ⚑ row conflicts with an owner decision already recorded in a design doc or milestone, or needs a 3D adaptation. Those rows are settled under [Decisions for the owner](#decisions-for-the-owner), not by an agent.

## Gates

| Gate | What it means | Milestone slice |
|---|---|---|
| **PT1: weapons** | Needed for Playtest 1: every job's weapon fires, reloads with real magazines and sounds right; the stun baton works; the M4 sits in an armory | [MVP1](mvp1-nuke-ops.md) M1c |
| **PT1: pinpointer** | Needed for Playtest 1: operatives and the Captain hold a pinpointer that points at the disk | MVP1 M14 |
| **PT1: drag + zero-g** | Needed for Playtest 1: drag a body or crate; push yourself back to the floor in zero-g | MVP1 M15 |
| **After PT1** | Part of the Nuke Ops round, but Playtest 1 doesn't wait for it | MVP1, after Playtest 1 |
| **Station: radio** | The station round: headsets gate radio, and each team gets its channel | [MVP2](mvp2-station-round.md) S4 |
| **Station: traitor + arrest** | The station round: a traitor, objectives, and handcuffs to arrest them | MVP2 S5 |
| **Station: cargo** | The station round: engineering and cargo basics, including dragging crates | MVP2 S7 |
| **Unscheduled** | Players expect it, but nobody has decided when it's needed | — |

Playtest 1 (PT1) is the current gate: eight players play Nuke Ops rounds on the always-on server.

## Operatives

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| N1 | Spawn geared: hardsuit, internals, magboots, gun, tools | must | — | done | in game | `code/modules/antagonists/nukeop/outfits.dm` `/datum/outfit/syndicate`; `code/game/machinery/suit_storage_unit.dm` `/obj/machinery/suit_storage_unit/syndicate` | ⚑ /tg/: ops spawn with jumpsuit, combat gloves and boots, a syndicate headset, the nuclear PDA, an e-dagger pen, a chameleon ID, the Ansem 10mm pistol, a survival box and a 25 TC uplink, and take the MODsuit (jetpack, no magboots) and tank from suit storage units on their shuttle; no toolbelt. SS3D's geared spawn stands in for the shuttle (Decision 6). SS3D: the C-20r, C4, minibomb and bomb beacon are bought on the uplink (N12, RE-SS3D/SS3D#1550), as in /tg/ |
| N2 | Spare magazines in the kit | must | PT1: weapons | missing | in game: magazine meshes for the security pistol, Stechkin and C-20r (`SecurityPistolMagazineMesh`, `StechkinMagazineMesh`, `C20RMagazineMesh`, from the reload animations); Drive `Officer_Pistol_Pack.blend` (magazines not yet separated) | `code/game/objects/structures/crates_lockers/closets/syndicate.dm` `/obj/structure/closet/syndicate/nuclear`; `code/modules/uplink/uplink_items/nukeops.dm` (ammo items) | /tg/ keeps five spare 10mm magazines in the ops' shuttle locker and sells more on the uplink, not in the spawn kit; the SS3D kit stands in for the locker. `antagonist-content.md` §6 first pass promises spare magazines; blocked on M1c physical magazines |
| N3 | Pinpointer toward the disk | must | PT1: pinpointer | done | SS3D-Art `locator` | `code/modules/modular_computers/file_system/programs/radar.dm` `/datum/computer_file/program/radar/fission360`; `code/modules/antagonists/nukeop/equipment/pinpointer.dm` `/obj/item/pinpointer/nuke/syndicate` | /tg/: every op's nuclear PDA runs the Fission360 disk tracker; the handheld pinpointer is a 2 TC uplink extra, and once the nuke is armed syndicate pinpointers switch to point at the ops' shuttle. Decision 2 (HUD compass while held) stands. Planned as MVP1 M14 in its own PR |
| N4 | Team radio channel | must | Station: radio | missing | — | `code/modules/antagonists/nukeop/outfits.dm` `/obj/item/radio/headset/syndicate/alt` (frequency locked to `FREQ_SYNDICATE`) | ⚑ /tg/: every op spawns with a syndicate headset locked to the team channel, and the leader's is loud (`command_radio`); a /tg/ player treats it as `must`. Operatives spawn with no headset. Needs radio gating (U14) to be meaningful Tier raised 2026-12-01 to match /tg/. |
| N5 | Briefing and objective on spawn | expected | — | done | — | `code/modules/antagonists/nukeop/datums/operative.dm` `/datum/antagonist/nukeop` (`forge_objectives`); `code/game/gamemodes/objective.dm` `/datum/objective/nuclear` | M4 squad draw and briefing |
| N6 | Role split: Commander, Corpsman, Operative | later | Unscheduled | missing | — | `code/modules/antagonists/nukeop/datums/operative_leader.dm` `/datum/antagonist/nukeop/leader` | ⚑ /tg/: only a Leader, who gets the nuke code paper, the war declarator, a loud radio and names the team; there is no Corpsman role. The war declarator (N13) hangs off it Tier lowered 2026-12-01: /tg/ has only a Leader. |
| N7 | Corpsman medical kit | later | Unscheduled | missing | partial (hypospray in SS3D-Art) | not in /tg/ as a role kit; nearest: `code/modules/uplink/uplink_items/nukeops.dm` `/datum/uplink_item/bundles_tc/medical` | ⚑ /tg/: no Corpsman; medical gear is medkits on the ops' shuttle, a syndicate medical duffel in the shuttle locker and a 25 TC medical bundle on the uplink. SS14 kit (`SyndicateOperativeMedicFull`) if the role is kept. Needs N6 Tier lowered 2026-12-01: no Corpsman in /tg/. |
| N8 | Take the disk, load it into the nuke | must | — | done | in game | `code/modules/antagonists/nukeop/equipment/nuclear_bomb/_nuclear_bomb.dm` `/obj/machinery/nuclearbomb` (disk `auth`); `code/modules/antagonists/nukeop/equipment/nuclear_authentication_disk.dm` `/obj/item/disk/nuclear` | /tg/ also lets ops use the station's own self-destruct nuke in the vault (`self_destruct.dm`) |
| N9 | Arm the nuke, countdown, station-wide announcement | must | — | done | in game | `_nuclear_bomb.dm` `/obj/machinery/nuclearbomb/proc/arm_nuke` | /tg/: timer 90 s by default (90 s to 60 min, set by the ops), arming raises Delta alert (U27); disarming needs the disk and the code, which crew rarely have. SS3D: 3 min and a crew defuse (`antagonist-content.md` §6) |
| N10 | Enter the nuke code; anchor the nuke | dropped | — | missing | — | `_nuclear_bomb.dm` `/obj/machinery/nuclearbomb` (`NUKEUI_AWAIT_CODE`, anchor toggle); `operative_leader.dm` (code paper) | ⚑ /tg/: the leader starts with the code on paper, and the nuke needs the disk, the code and the safety off, and can be bolted down. Owner decided 2026-11-18 to keep SS3D's plain timed charge (Decision 5) |
| N11 | Detonation ends the round with a result screen | must | — | done | — | `code/modules/antagonists/nukeop/datums/operative_team.dm` `/datum/team/nuclear/proc/get_result`; `_nuclear_bomb.dm` `really_actually_explode` | ⚑ /tg/: a detonation on the station ends the round with a cinematic, and the result also depends on the ops escaping on their shuttle; dead ops don't end the round, which ends when the evacuation shuttle leaves (crew win = disk on board). SS3D ends on ops dead or restrained (`antagonist-content.md` §6) |
| N12 | Uplink with telecrystals: open, browse, buy | must, after Playtest 1 | — | done | in game | `code/modules/uplink/uplink_devices.dm` `/obj/item/uplink/nuclear`; `code/modules/uplink/uplink_items/` | /tg/: a separate uplink device in each op's backpack, 25 TC each, which fits Decision 4 better than the PDA tab in `antagonist-content.md` §4. Shipped in RE-SS3D/SS3D#1550 |
| N13 | Declare war (+40 TC, crew warned, departure delayed) | later | Unscheduled | missing | none: war declarator (a handheld Syndicate device) | `code/modules/antagonists/nukeop/equipment/nuclear_challenge.dm` `/obj/item/nuclear_challenge` | /tg/: the leader can declare within the first 5 minutes; the team gets 280 TC split across the ops' uplinks, and the evacuation shuttle is held for 25 minutes. Owner decided 2026-11-18: later, with the shuttle (Decision 6) |
| N14 | Uplink stock: firearms, ammo, explosives, melee, wearables, medicine | must, after Playtest 1 | After PT1 | partial | SS3D-Art `bulldogshotgun`, `l6`, `energyswords`, `fraggrenades`, `riotshield`; in game: C20R, C4, minibomb, Syndicate bomb | `code/modules/uplink/uplink_items/nukeops.dm`; `code/modules/uplink/uplink_items/suits.dm` | /tg/ sells weapon cases (Bulldog, C-20r, Ansem, revolver, L6 SAW, energy sword and shield), their magazines, C-4/X-4, minibombs, the Syndicate bomb, a Core Equipment Box (doorjack, C-4, stimpack, freedom implant, shield module) and reinforcements. The uplink sells a first stock (RE-SS3D/SS3D#1550) |
| N15 | Start off-station and travel in (shuttle) | later | Unscheduled | missing | — | `code/modules/shuttle/shuttle_consoles/syndicate.dm` `/obj/machinery/computer/shuttle/syndicate`; `_maps/shuttles/infiltrator/infiltrator_basic.dmm` | /tg/: ops start on their base, suit up and fly the infiltrator in, which carries the nuke, suits and supplies. Owner decided 2026-11-18: later; a spawn pad stands in (Decision 6) |
| N16 | Jetpack through vacuum | later | Unscheduled | missing | none: jetpack (only a game-icons SVG exists) | `code/modules/mod/mod_types.dm` `/obj/item/mod/control/pre_equipped/nuclear` (`/obj/item/mod/module/jetpack/advanced`) | ⚑ /tg/: every op's MODsuit has a jetpack module, so a /tg/ player expects it at spawn. Owner decided: waits for a model; zero-g movement (U31) covers moving without one (Decision 6) |
| N17 | Toggle hardsuit helmet | expected | Unscheduled | missing | in game | `code/modules/mod/mod_activation.dm` `/obj/item/mod/control/proc/toggle_activate`, `quick_deploy` | /tg/: deploy the MODsuit's parts and activate it. SS3D seals hardsuit + helmet as separate items |
| N18 | Syndicate bomb: place, set timer, defuse | later | — | done | in game | `code/game/machinery/syndicatebomb.dm` `/obj/machinery/syndicatebomb` | /tg/ sells it on the nuke ops uplink (N14) |

## Crew by job

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| C1 | Captain: hold or hide the disk | must | — | done (vault) | in game | `code/modules/antagonists/nukeop/equipment/nuclear_authentication_disk.dm` `/obj/item/disk/nuclear`; `_maps/map_files/MetaStation/MetaStation.dmm` | /tg/ maps the disk in the Captain's office and the Captain usually carries it; SS3D design puts it in the vault. Both work. /tg/'s disk also can't leave the station (U32) |
| C2 | Captain: own pinpointer to find the disk again | expected | PT1: pinpointer | done | SS3D-Art `locator` | `code/modules/antagonists/nukeop/equipment/pinpointer.dm` `/obj/item/pinpointer/nuke`; `code/game/objects/structures/crates_lockers/closets/secure/security.dm` `/obj/structure/closet/secure_closet/hos` | ⚑ /tg/: the station's disk pinpointer is in the Head of Security's locker, not the Captain's. With no HoS in MVP1 the Captain holding it is a fair stand-in; Decision 2 stands. Same item as N3 |
| C3 | Captain: broad access ID | expected | — | done | — | `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/captain` | All access in /tg/; not re-verified in SS3D code |
| C4 | Captain: station announcement from a console | expected | Unscheduled | missing | SS3D-Art `consolecmd`, `requestconsole` | `code/game/machinery/computer/communications.dm` `/obj/machinery/computer/communications`; `code/datums/communications.dm` `make_announcement` | Only server-side station cues exist. The same console calls the emergency shuttle in /tg/ (U36) |
| C5 | Security: fire and reload | must | — | done | in game | `code/modules/jobs/job_types/security_officer.dm` `/datum/outfit/job/security`; `code/modules/projectiles/guns/energy/stun.dm` `/obj/item/gun/energy/disabler` | ⚑ /tg/: officers spawn with a disabler, an energy gun that recharges in a wall recharger and is never reloaded; ballistic guns with magazines are armory or uplink items |
| C6 | Security: spare magazine in kit | expected | PT1: weapons | missing | in game: the security pistol's magazine mesh (`SecurityPistolMagazineMesh`), see N2 | not in /tg/ | ⚑ /tg/: no officer magazine, since the disabler recharges. It follows from SS3D's ballistic sidearm. Same blocker as N2 |
| C7 | Security: handcuff someone | must, after Playtest 1 | Station: traitor + arrest | missing | SS3D-Art `handcuffs`, `cablerestraints` | `code/game/objects/items/handcuffs.dm` `/obj/item/restraints/handcuffs` | ⚑ /tg/: every officer spawns with handcuffs in a pocket, and arrest is security's core verb; a /tg/ player expects `must`. `antagonist-content.md` §6 gives crew the win when every operative is "dead or restrained". Owner decided 2026-11-18: after Playtest 1, with U9 (Decision 3) Tier raised 2026-12-01 to match /tg/. |
| C8 | Security: stun baton knockdown | expected | PT1: weapons | partial | in game | `code/game/objects/items/weaponry/melee/baton.dm` `/obj/item/melee/baton/security`; `code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/security/full` | /tg/: the baton comes on the security belt in the officer's locker. Awaits the owner's hand test (M1c) |
| C9 | Security: flash | expected | Unscheduled | missing | SS3D-Art `flash` | `code/modules/assembly/flash.dm` `/obj/item/assembly/flash/handheld` | /tg/: officers spawn with one in a pocket |
| C10 | Security: armory with lethal guns | expected | PT1: weapons | missing | in game (M4), SS3D-Art shotguns | `code/game/objects/structures/crates_lockers/closets/secure/security.dm` `/obj/structure/closet/secure_closet/armory2`, `armory3`; mapped laser guns and e-guns | /tg/ armory: riot shotguns, laser guns and energy guns behind armory access. M1c open: the M4 in an armory |
| C11 | Engineer: seal a hull breach | must | — | done | in game | `code/game/objects/items/stacks/tiles/tile_iron.dm` `/obj/item/stack/tile/iron`; `code/game/objects/items/stacks/sheets/sheet_types.dm` `/obj/item/stack/sheet/iron`; `code/game/objects/items/holosign_creator.dm` `/obj/item/holosign_creator/atmos` | /tg/: tiles on the plating, girders and walls from iron sheets, holofans as a stopgap |
| C12 | Engineer: refill a spaced room | expected | — | done | in game | `code/modules/atmospherics/machinery/air_alarm/air_alarm_modes.dm` `/datum/air_alarm_mode/refill` | Air alarm + supply network (#285) |
| C13 | Engineer: spawn with a tool belt | expected | — | done | in game | `code/modules/jobs/job_types/station_engineer.dm` `/datum/outfit/job/engineer`; `code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/utility/full/engi` | |
| C14 | Engineer: build from a construction list | expected | Unscheduled | partial | — | `code/game/objects/items/stacks/stack_recipe.dm` `/datum/stack_recipe` | /tg/: use a sheet stack in hand to get its recipe list. SS3D: radial "Construct X" per target, no recipe browser |
| C15 | Engineer: open a wire panel; cut, mend, pulse | later | Unscheduled | missing | — | `code/datums/wires/_wires.dm` `/datum/wires` | `hacking-interface.md` is deferred |
| C16 | Doctor: scan a patient with a health analyzer | must | — | done | in game `healthscanner` | `code/game/objects/items/devices/scanners/health_analyzer.dm` `/obj/item/healthanalyzer` | Live vitals scan shipped in RE-SS3D/SS3D#1544 |
| C17 | Doctor: treat brute and burn | must | — | done | in game | `code/game/objects/items/stacks/medical.dm` `/obj/item/stack/medical/bruise_pack`, `/obj/item/stack/medical/ointment`, `/obj/item/stack/medical/mesh` | Patches + dressings |
| C18 | Doctor: stop bleeding with gauze | expected | — | done | in game | `code/game/objects/items/stacks/medical.dm` `/obj/item/stack/medical/wrap/gauze` | /tg/: gauze slows a bleeding wound; sutures close it |
| C19 | Doctor: defibrillate | expected | — | done | in game | `code/game/objects/items/tools/medical/defib.dm` `/obj/item/defibrillator` | |
| C20 | Anyone: emergency medipen on a critical body | expected | Unscheduled | missing | SS3D-Art `hypospray`; no medipen model | `code/modules/reagents/reagent_containers/hypospray.dm` `/obj/item/reagent_containers/hypospray/medipen`; `code/game/objects/items/storage/boxes/job_boxes.dm` `/obj/item/storage/box/survival` | /tg/: every crew survival box holds one epinephrine medipen |
| C21 | Assistant: spawn with ID, headset, maintenance access | expected | — | done | in game | `code/modules/jobs/job_types/assistant/assistant.dm` `/datum/outfit/job/assistant`; `code/datums/id_trim/jobs.dm` | ⚑ /tg/: assistants get an ID and headset, but maintenance access only when the `ASSISTANTS_HAVE_MAINT_ACCESS` config flag is on, and it is off by default |

## Universal

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| U1 | Move, walk/run toggle, sprint | must | — | done | — | `code/modules/mob/mob_movement.dm` `/mob/living/proc/toggle_move_intent` | /tg/ has walk/run but no sprint; SS3D's sprint is an addition. M1m |
| U2 | Pick up, drop, swap hands, use in hand | must | — | done | — | `code/modules/mob/mob.dm` `/mob/proc/swap_hand`; `code/_onclick/item_attack.dm` `/obj/item/proc/attack_self` | |
| U3 | Use a held item on a target | must | — | done | — | `code/_onclick/item_attack.dm` `/obj/item/proc/melee_attack_chain` | |
| U4 | Throw an item | must | — | done | — | `code/modules/mob/living/living_item_handling.dm` `/mob/proc/throw_item` | Throw mode (R), the same key as /tg/ |
| U5 | Examine, including a body's wounds | must | — | done | — | `code/modules/mob/living/carbon/examine.dm` `/mob/living/carbon/examine` | |
| U6 | Combat mode, melee, shoot | must | — | done | — | `code/modules/mob/living/living_defense.dm` `/mob/living/proc/set_combat_mode` | /tg/: combat mode on/off (F); right-click in combat mode shoves (U33). SS3D: Help/Harm intent (F) |
| U7 | **Pull and drag a body or object** | must | PT1: drag + zero-g | done | — | `code/modules/mob/living/living.dm` `/mob/living/start_pulling` | MVP1 M15 ([plan](../archive/plans/drag-and-zero-g.plan.md)): anyone can be dragged on a rope (standing, SSD, Downed, Critical, dead) plus lockers, girders, the bomb and crates; a standing player breaks free by moving. /tg/: the pulled player breaks free with Resist (U35). Owner decided 2026-11-18: `must` (Decision 1). Mechanics only: drag animations are follow-up work |
| U8 | Strip: take from another body | must | — | done | — | `code/datums/elements/strippable.dm` `/datum/element/strippable`, `/datum/strip_menu` | Search + Take |
| U9 | Strip: put an item on another body | expected, after Playtest 1 | Station: traitor + arrest | missing | — | `code/datums/elements/strippable.dm` `/datum/strip_menu` | Dress, put on a mask, cuff. Lands with C7 (Decision 3) |
| U10 | Open doors with ID access | must | — | done | in game | `code/game/machinery/doors/airlock.dm` `/obj/machinery/door/airlock`; `code/modules/jobs/access.dm` `/atom/movable/proc/allowed` | |
| U11 | Pry an unpowered airlock with a crowbar | expected | — | done | — | `code/game/machinery/doors/airlock.dm` `/obj/machinery/door/airlock/try_to_crowbar` | MVP1 M12; shipped in RE-SS3D/SS3D#1561 with /tg/'s unpowered rule |
| U12 | Open, close and lock lockers | expected | — | done | in game | `code/game/objects/structures/crates_lockers/closets.dm` `/obj/structure/closet/proc/togglelock` | |
| U13 | Local speech, whisper, shout | must | — | done | — | `code/modules/mob/living/living_say.dm` `/mob/living/say`, `/mob/living/whisper` | /tg/ has no shout verb: ending a line with "!" yells |
| U14 | Radio over a headset, channels by key | must | Station: radio | partial | — | `code/game/objects/items/devices/radio/headset.dm` `/obj/item/radio/headset`; `code/modules/mob/living/living_say.dm` `department_radio_keys` | Sends, but the headset requirement is data only ("until MVP2 gating") |
| U15 | Emote by text or menu | expected | Unscheduled | partial | — | `code/datums/emotes.dm` `/datum/emote`; `code/modules/mob/emote.dm` `/mob/proc/emote` | /tg/: `*name` in chat or the emote verb. Emotes render, but no player trigger was found |
| U16 | Toggle internals | must | — | done | — | `code/modules/mob/living/carbon/inventory.dm` `/mob/living/carbon/proc/open_internals` | |
| U17 | Decompression vents air and pulls bodies | must | — | done | — | `code/modules/atmospherics/environmental/LINDA_turf_tile.dm` `/turf/open/proc/high_pressure_movements` | M8 |
| U18 | Breathing and suffocation | expected | — | done | — | `code/modules/mob/living/carbon/life.dm` `/mob/living/carbon/proc/breathe`, `check_breath` | |
| U19 | Equip and unequip clothing slots | expected | — | done | — | `code/modules/mob/inventory.dm` `/mob/proc/equip_to_slot_if_possible` | |
| U20 | Open backpack and belt | expected | — | done | — | `code/datums/storage/storage.dm` `/datum/storage` | |
| U21 | Crawl when downed | expected | — | done | — | `code/__DEFINES/combat.dm` `CRAWLING_ADD_SLOWDOWN`; `code/modules/mob/living/living.dm` `set_resting` | /tg/: anyone on the floor crawls slowly, including in soft crit. M1s |
| U22 | Lie down or rest by choice | expected | Unscheduled | missing | — | `code/modules/mob/living/living.dm` `/mob/living/proc/toggle_resting` | /tg/: the Rest button on the HUD. Owner decided 2026-11-18: `expected`, reusing the Downed crawl pose (Decision 7). Playing dead is classic SS13 |
| U23 | Buckle to a chair or bed | expected | Unscheduled | partial | in game: chairs, beds; SS3D-Art `shuttleseat`, `stools` | `code/game/objects/buckling.dm` `/atom/movable/proc/buckle_mob`; `code/game/objects/structures/beds_chairs/chair.dm` `/obj/structure/chair` | `SitInteraction` exists, but no prefab has a `SeatAnchor` |
| U24 | Bleed, go critical, die | expected | — | done | — | `code/modules/mob/living/blood.dm` `/mob/living/proc/bleed`; `code/__DEFINES/combat.dm` `HEALTH_THRESHOLD_CRIT` | |
| U25 | Catch fire; stop, drop and roll | expected | Unscheduled | unverified | — | `code/modules/mob/living/living.dm` `/mob/living/proc/ignite_mob`, `/mob/living/proc/resist_fire` | /tg/: Resist while burning rolls you on the floor (U35). The flamethrower and napalm exist; burning bodies not checked |
| U26 | Fire extinguisher | expected | After PT1 | missing | in game `fire-extinguisher`; SS3D-Art cabinets | `code/game/objects/items/tools/extinguisher.dm` `/obj/item/extinguisher` | /tg/ puts extinguisher cabinets in every hallway; with a flamethrower in the arsenal `expected` fits. In the MVP1 feel pass |
| U27 | Station alert level on nuke arm | expected | Unscheduled | partial | — | `code/controllers/subsystem/security_level.dm` `/datum/controller/subsystem/security_level/proc/set_level` (`SEC_LEVEL_DELTA` from `arm_nuke`) | /tg/: Delta alert with its own announcement and siren, which drops back when the nuke is disarmed. SS3D: announcement only; no alert state or lighting change |
| U28 | Observe as a ghost after death | expected | — | done | — | `code/modules/mob/dead/observer/observer.dm` `/mob/dead/observer`, `ManualFollow` | /tg/ ghosts orbit (follow) any mob or object; SS3D has no follow-lock |
| U29 | Crates: open, close, drag | expected | Station: cargo | partial | in game `crates` | `code/game/objects/structures/crates_lockers/crates.dm` `/obj/structure/closet/crate` | Crates arrived with cargo's first pass (RE-SS3D/SS3D#1562); crates drag (U7) |
| U30 | Radial verb menu for extra actions | expected | — | done | — | not in /tg/ as a general menu: BYOND right-click verbs, alt/ctrl-click and per-item radial menus | SS3D's adaptation of right-click verbs |
| U31 | **Move in zero-g: push off structures, drift, throw to propel** | must | PT1: drag + zero-g | done | — | `code/game/atoms_movable.dm` `/atom/movable/proc/Process_Spacemove`, `newtonian_move`; jetpack in N16 | MVP1 M15: a knockdown over open space recovers into floating; traction and braking near structures; throwing pushes you back, as in /tg/. Owner decided 2026-11-18: `must` (Decision 1) |
| U32 | The disk can't leave the station: thrown into space or destroyed, it reappears on the station | expected | After PT1 | missing | — | `code/datums/components/stationloving.dm` `/datum/component/stationloving`; `nuclear_authentication_disk.dm` | /tg/: keeps the round winnable for ops when the crew spaces the disk. SS3D has no such guard Accepted 2026-12-01. |
| U36 | Call the emergency shuttle and evacuate; the round ends when it leaves | expected | Unscheduled | missing | SS3D-Art `shuttle`, `shuttleseat` | `code/controllers/subsystem/shuttle.dm` `requestEvac`; `code/modules/shuttle/mobile_port/variants/emergency/emergency.dm` `/obj/docking_port/mobile/emergency` | /tg/: the crew's way to end a Nuke Ops round (crew win = disk on the shuttle, N11). `RoundOutcome.cs` already notes "Evacuation joins when shuttles exist" Accepted 2026-12-01. |

## Later

Held back, so agents don't start them without the owner: door remote, Captain's antique laser, mindshield implant; criminal records, forensics; airlock electronics; cryo, stasis, surgery, chemistry; radio jammer, implants, reinforcements, lone operative, the station's self-destruct nuke; AI and cyborgs (bolting doors, cameras); flashbangs, PDA messaging; climbing tables, sleeping, pointing, slipping, hunger, temperature; encryption-key swaps; stack splitting. Source: /tg/station features outside the minimum Nuke Ops round.

## /tg/ re-check (2026-12-01)

Every row was re-checked against /tg/station when the owner made it the gameplay spec. Rows where /tg/ plays differently carry ⚑ and a "/tg/: …" note; owner decisions below still stand. **The owner accepted the recommendations on 2026-12-01:** N4 and C7 to `must`, N6 and N7 to `later`, U32 and U36 moved into the Universal table, U34 kept as a later combat move (restraint stays with handcuffs). The other items stay open:

- ⚑ N1: /tg/ ops suit up from suit storage units on their shuttle and carry no toolbelt; the SS3D spawn kit stands in (Decision 6). No change proposed.
- ⚑ N4: /tg/ ops always have a locked team headset; propose Tier `expected` → `must` (Gate unchanged, Station: radio).
- ⚑ N6: /tg/ has only a Leader (code paper, war declarator, loud radio, team name); propose renaming the row to "Leader role" and Tier `expected` → `later` (it only carries N13, which is `later`).
- ⚑ N7: no Corpsman in /tg/; propose Tier `expected` → `later`, or drop and rely on medkits in the ops' kit and an uplink medical bundle (N14).
- ⚑ N10: /tg/ needs the code and lets ops bolt the nuke down; Decision 5 (dropped) stands. No change.
- ⚑ N11: /tg/ results also depend on the ops' shuttle escape and the evacuation shuttle; SS3D ends the round on ops dead or restrained (`antagonist-content.md` §6). No change; see U36.
- ⚑ N16: every /tg/ op has a jetpack module; Decision 6 stands. Revisit if a jetpack model appears.
- ⚑ C2: /tg/'s station pinpointer is in the HoS locker; with no HoS, keep the Captain's. No change.
- ⚑ C5: /tg/ officers carry a recharging disabler, not a magazine pistol. No tier change; the owner may want an energy sidearm later.
- ⚑ C6: follows from SS3D's ballistic sidearm, not from /tg/; propose keeping `expected` while the sidearm is ballistic, or `later` if security moves to an energy gun.
- ⚑ C7: /tg/ officers spawn with handcuffs; propose Tier `expected` → `must` (Gate unchanged, Station: traitor + arrest).
- ⚑ C21: /tg/ assistants have no maintenance access by default (config flag off); propose keeping SS3D's maintenance access as a deliberate choice, or removing "maintenance access" from the row.

**Proposed new rows**, not yet in the tables above:

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| N19 | Get through a locked airlock with an override card (doorjack/emag) | expected | After PT1 | missing | none: doorjack (an override card) | `code/game/objects/items/emags.dm` `/obj/item/card/emag/doorjack`; `code/game/objects/items/storage/uplink_kits.dm` `/obj/item/storage/box/syndie_kit/core_gear` | /tg/: the first item in the "Essential" Core Equipment Box; with C-4 and crowbars it's how ops get through the station. Moves "emag" out of Later |
| N20 | Operatives' bodies blow up on death (explosive implant) | later | Unscheduled | missing | — | `code/game/objects/items/implants/implant_explosive.dm` `/obj/item/implant/explosive` (`on_death`) | /tg/: every op is implanted, and a dead op detonates, which denies the crew their gear. Replaces SS14's death acidifier in Later |
| C22 | Engineer: weld an airlock shut | expected | Unscheduled | missing | SS3D-Art `welderflame` (effect only) | `code/game/machinery/doors/airlock.dm` `/obj/machinery/door/airlock/welder_act` | /tg/ crew's standard way to slow ops down; it also needs a welder |
| U33 | Shove: right-click in combat mode to push, knock down against a wall, make someone drop a held item | expected | Unscheduled | missing | — | `code/modules/mob/living/living_defense.dm` `/mob/living/proc/disarm` | /tg/'s non-lethal counter in every fight, including disarming a gun |
| U34 | Grab: upgrade a pull to an aggressive grab, then a neck grab | later | Unscheduled | missing | — | `code/modules/mob/living/living_defense.dm` `/mob/living/proc/grippedby` | /tg/: holds a victim in place and stops them using items; builds on U7 Owner 2026-12-01: a combat move, later; restraint stays with handcuffs (station Decision 6). |
| U35 | Resist: break a pull or grab, unbuckle, slip out of cuffs, stop-drop-roll | expected | Unscheduled | partial | — | `code/modules/mob/living/living.dm` `/mob/living/proc/resist` | /tg/: one Resist key covers all of these. SS3D: a standing player breaks a pull by moving (U7); cuffs and fire still need it (C7, U25) |

## Decisions for the owner

Each was a conflict between SS14 and a recorded SS3D decision. These rulings are provisional until the owner moves them into a design doc ([Documents/SKILL.md](../SKILL.md)); a design doc wins where they differ. All seven were decided by the owner on 2026-11-18. New conflicts go here as open items; agents don't settle them.

1. ~~**Dragging bodies (U7).**~~ **Decided 2026-11-18: `must`, together with moving in zero-g (U31).** Pulling is core in SS14. Without it, the Doctor can't bring a downed crew member to safety and nobody can carry off a disk holder. The owner added zero-g movement: today, anyone who loses their footing without magboots ragdolls with no way to move. Both land before Playtest 1 as MVP1 M15; the slice ships with the code PR.
2. ~~**Pinpointer (N3, C2).**~~ **Decided 2026-11-18: `must`; a HUD compass shown while the pinpointer is in hand.** That's the easiest form for now; an arrow on the held model can come later. `antagonist-content.md` §6 already lists the pinpointer in the first pass, so the code is behind the design. The Captain's pinpointer (C2) is the same item.
3. ~~**Handcuffs (C7).**~~ **Decided 2026-11-18: `expected`, after Playtest 1, together with U9 (put an item on another body).** Until then, crew win only by killing the operatives, even though the §6 rule says "dead or restrained".
4. ~~**Uplink (N12–N14).**~~ **Decided 2026-11-18: `must` for the gate after Playtest 1.** A standalone uplink item opens a machine-interface panel. This deviates from `antagonist-content.md` §4 (a PDA tab) until the PDA exists; the logged ledger and items that appear directly still apply. Shipped in RE-SS3D/SS3D#1550; its Claude Design brief is archived: [uplink-ui-design-prompt](../archive/plans/uplink-ui-design-prompt.md).
5. ~~**Nuke code and anchoring (N10).**~~ **Decided 2026-11-18: dropped for now.** SS3D's plain timed charge stays.
6. ~~**Travel phase (N15, N13, N16).**~~ **Decided 2026-11-18: shuttle and war declaration later.** The owner wanted the jetpack now if art exists. SS3D-Art has only an icon, no model, so it waits too.
7. ~~**Rest by choice (U22).**~~ **Decided 2026-11-18: `expected`**, reusing the Downed crawl pose.

## Ready next

Rows that aren't done, whose owner decision (if any) is made, and have art or need none, **drawn from the current gate first** (the `PT1` gates), then the next gate. `unscheduled` rows wait until the owner assigns them a gate. Agents pick from the top:

1. **N3 + C2** pinpointer with a HUD compass while it's in hand (PT1: pinpointer)

Current gate, in flight elsewhere, don't duplicate: N2/C6 and C10 weapons (magazines, the armory), C8 stun baton (hand test).

After Playtest 1 (`after Playtest 1` and MVP2 slices): N12/N14 uplink stock; U14 + N4 radio gating and the operative channel (Station: radio); C7 + U9 handcuffs and putting items on another body (Station: traitor + arrest); U29 crate dragging (Station: cargo, needs U7).

Unscheduled, waiting for a gate: U15 emotes, U22 rest by choice, U23 seats, C9 flash, C20 medipen, U27 alert state, N17 helmet toggle, N6 + N7 operative roles and Corpsman kit, C4 announcement console, U25 burning bodies, C14 recipe browser.

## Maintenance

Update a row's **SS3D** column when its work ships, as part of `update-system-docs`. Re-derive the tiers only when the owner changes the target round. Add a row only with a /tg/ source or an owner decision.
