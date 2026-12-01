> Purpose: the jobs a station round should have and, per job, the player interactions that make it worth playing, from /tg/station as the default gameplay spec and SS14 as the source for item lists, crossed against what SS3D has and what art exists
> Status: draft — job roster and decisions 1–20 decided by the owner 2026-12-01; the row gates and the remaining /tg/ re-check items await the owner
> Owner sign-off: —
> Scope: every /tg/station job; full depth only for the jobs gated to MVP2
> Sources: /tg/station `tgstation/tgstation` at `44f537bd` (2026-12-01), every row and the roster re-checked; SS14 `space-wizards/space-station-14` at `f5d967135b` for item lists and numbers. SS3D audit of `57eb3dca7` (2026-12-01).

# Expected content: station round

The sibling of [expected-content.md](expected-content.md), which covers the Nuke Ops round. That catalog lists interactions; this one first decides **which jobs exist at which gate**, then lists what each job needs to do. Tiers and columns match the Nuke Ops catalog: `must` is the minimum for the job to be worth playing, `expected` is what players notice missing in their first rounds, `later` comes after.

The work runs in four steps:

1. **Job roster** (decided 2026-12-01): every /tg/ job assigned to a gate.
2. **What each job does** (written 2026-12-01): one section per job with its core loop and interaction rows. MVP2 jobs get full depth; MVP3 jobs only their `must` rows; MVP4 jobs one line.
3. **MVP2 by job**: the `must` rows of the MVP2 jobs become the acceptance criteria in [mvp2-station-round.md](mvp2-station-round.md).
4. **Art wishlist**: a generated, ranked list of every row whose art is `none`, for artists.

## Job gates

| Gate | What it means |
|---|---|
| **MVP2** | Must exist for a bare-bones station round ([mvp2-station-round.md](mvp2-station-round.md)) |
| **MVP3** | Departments with depth: heads of staff and a second job per department ([INDEX](INDEX.md) Beyond MVP2) |
| **MVP4** | The full ensemble on a large map with 30+ players |
| **Skip** | Not planned; the reason is in the row |

## Job roster

/tg/ slot counts are each job datum's `total_positions / spawn_positions` (`code/modules/jobs/job_types/*.dm`; a server can override them in `config/jobconfig.toml`). Spawn positions are filled at round start, total positions cap late joins. `∞` is the overflow role: `SSjob.overflow_role` (Assistant) lifts its cap (`code/controllers/subsystem/job.dm` `set_overflow_role`). Security Officer scales with the crew: `setup_officer_positions` sets it to `min(12, max(5, players / security_scaling_coeff))`. **Maps** counts how many of /tg/'s six station maps (Meta, Delta, IceBox, Kilo, Nebula, Tram) place a `/obj/effect/landmark/start/<job>` for the job. All six place one for every regular job, so the column mostly confirms each job has a mapped spawn. Department follows the datum's `departments_list`.

### MVP2 — seven jobs

| Job | Department | SS3D | /tg/ slots (total / spawn) | Maps | Why this gate |
|---|---|---|---|---|---|
| Captain | Command | done | 1 / 1 | 6/6 | Holds the disk, approves cargo orders over the threshold (Command access), the only head of staff at this gate |
| Security Officer | Security | done | 5 / 5, scales to 12 | 6/6 (plus `depsec/*` department posts) | Stops the traitor: stun, cuff, brig (MVP2 S5) |
| Station Engineer | Engineering | done | 5 / 5 | 6/6 | Keeps power, air and the hull working (MVP2 S2) |
| Medical Doctor | Medical | done | 6 / 4 | 6/6 | Treats and revives (MVP2 S3) |
| Cargo Technician | Cargo | missing | 5 / 3 | 6/6 | Runs the ordering console and the cargo pad from cargo's first pass (MVP2 S7) |
| Janitor | Service | missing | 2 / 1 | 6/6 | The one Service job: a job that isn't about combat or emergencies (Decision 1) |
| Assistant | Assistant (no department) | done | ∞ (overflow; datum says 5 / 5) | 6/6 | The default job and the fallback when preferences don't fit |

### MVP3 — departments with depth

| Job | Department | /tg/ slots (total / spawn) | Maps | Why this gate |
|---|---|---|---|---|
| Head of Security | Security, Command | 1 / 1 | 6/6 | Leads security; needs more than one officer to lead |
| Warden | Security | 1 / 1 | 6/6 | Runs the brig and armory; needs brig timers and prisoner processing |
| Chief Engineer | Engineering, Command | 1 / 1 | 6/6 | Head of engineering; needs a department big enough to lead |
| Atmospheric Technician | Engineering | 3 / 2 | 6/6 | SS3D's atmos machinery is already deep enough to make this a real job |
| Chief Medical Officer | Medical, Command | 1 / 1 | 6/6 | Head of medical |
| Chemist | Medical | 2 / 2 | 6/6 | Needs chemistry depth (MVP3 per the hub) |
| Paramedic | Medical | 2 / 2 | 6/6 | Retrieves bodies; cheap once dragging and medical work |
| Quartermaster | Cargo, Command | 1 / 1 | 6/6 | Needs the cargo economy (exports, shuttle) to be worth a head |
| Head of Personnel | Service, Command | 1 / 1 | 6/6 | Changes IDs at the ID console (`id-access.md`); needs late join and job changes. In /tg/ the HoP is also the head of Service |
| Research Director | Science, Command | 1 / 1 | 6/6 | Science has no design yet beyond robotics (`ai-cyborgs.md`) |
| Scientist | Science | 5 / 3 | 6/6 | Same: the whole department waits for a science design |
| Bartender | Service | 1 / 1 | 6/6 | Needs drinks with effects (substances metabolism) |
| Cook (SS14: Chef) | Service | 2 / 2 | 6/6 | Needs food and cooking. /tg/ titles the first cook "Chef" (`JOB_CHEF` alt title, `id_trim/job/cook/chef`) |
| Botanist | Service | 3 / 2 | 6/6 | Needs plant growing; feeds the Cook and Bartender |

### MVP4 — the full ensemble

| Job | Department | /tg/ slots (total / spawn) | Maps | Why this gate |
|---|---|---|---|---|
| AI (SS14: Station AI) | Silicon | 1 / 1 | 6/6 | `ai-cyborgs.md`; the hub puts AI and cyborgs at MVP4 |
| Cyborg | Silicon | 0 / 3 (round start only; later borgs are built in robotics) | 6/6 | Same |
| Roboticist | Science | 2 / 2 | 6/6 | **(proposed)** Builds and repairs cyborgs and mechs, so it arrives with Cyborg |
| Detective | Security | 1 / 1 | 6/6 | Needs forensics, which is on the held-back list |
| Shaft Miner (closest to SS14's Salvage Specialist) | Cargo | 3 / 3 | 6/6 | Needs off-station travel (mining shuttle) and mining. Not 1:1: /tg/'s miner mines Lavaland or the Icemoon rather than salvaging wrecks. Keeps Salvage Specialist's gate |
| Clown | Service | 1 / 1 | 6/6 | Iconic; needs slipping (Decision 3) |
| Mime | Service | 1 / 1 | 6/6 | Mostly a roleplay rule (no speech) |
| Chaplain | Service | 1 / 1 | 6/6 | Flavor job |
| Lawyer | Service | 2 / 2 | 6/6 | Needs a legal process to work inside |
| Curator (SS14: Librarian) | Service | 1 / 1 | 6/6 (landmark is still `start/librarian`) | Needs books and writing. /tg/'s Curator also reports station news, which covers SS14's Reporter |
| Psychologist | Service (SS14: Medical) | 1 / 1 | 6/6 | Mostly roleplay |
| Coroner | Medical | 1 / 1 | 6/6 | **(proposed)** Autopsies and the morgue; needs autopsy surgery and medical records |
| Geneticist | Science | 2 / 2 | 6/6 | **(proposed)** Needs a DNA and mutation system, which has no design |
| Prisoner | none (spawns in the permabrig) | 0 / 4 (round start only) | 6/6 | **(proposed)** Needs a permanent brig and the Warden's processing (WRD1–WRD4) |
| Musician | SS14 only | — | — | SS14-only job: /tg/ has no Musician; anyone can play an instrument (`code/modules/instruments/items.dm` `/obj/item/instrument`). Keeps its gate |
| Reporter | SS14 only | — | — | SS14-only job: /tg/'s Curator reports the news on the newscaster. Keeps its gate |
| Service Worker | SS14 only | — | — | SS14-only generic Bar and Kitchen helper. Keeps its gate |

### Skip

| Job | Reason |
|---|---|
| Security Cadet, Medical Intern, Technical Assistant, Research Assistant | SS14-only trainee jobs, gated by playtime; /tg/ has none and gates real jobs by playtime instead (`config/jobconfig.toml` "Playtime Requirements"). Without player accounts (`player-accounts.md`) there is no playtime to gate on. Revisit with accounts (Decision 4) |
| Visitor | SS14 only. Not a crew job; joins with no access |
| Bitrunner | **(proposed)** /tg/ Cargo job, 3 / 3, landmarks on 6/6 maps (`code/modules/bitrunning/job.dm`). Its whole loop is the virtual-domain system (`/obj/machinery/quantum_server`), which nothing else in SS3D needs |
| Bridge Assistant, Cargo Gorilla, Human AI, Pun Pun, Veteran Advisor | **(proposed)** /tg/ station-trait jobs: 0 / 0 slots unless a random station trait opens them (`code/modules/jobs/job_types/station_trait/`) |
| Central Command, ERT, CBURN, Death Squad | Spawned by admins, not picked in the lobby; belong to admin tools (/tg/: `code/modules/jobs/job_types/ert/`) |
| Fun roles (cluwne, wizard gear, and so on) | Admin events |

Virologist was removed from /tg/ (no job datum) and isn't in SS14's roster either, so it gets no row.

## MVP2 jobs

Each job opens with its **core loop**: what fills a 20-minute shift, who the job depends on and who depends on it. **Every Gate in these tables is an agent proposal (2026-12-01); the owner assigns gates.** `S1`–`S7` are [MVP2](mvp2-station-round.md) slices; "new slice" means the Janitor needs one. `MVP1 (Cn)` means the row is already gated in the Nuke Ops catalog. Rows marked ⚑ are open under [Decisions for the owner](#decisions-for-the-owner).

### Captain

**Core loop.** The /tg/ Captain's shift is coordination. They hear every department on the captain's headset, make priority announcements and set the alert level (green or blue) at the communications console, call or recall the evacuation shuttle, and hand out access at the ID console. They keep the nuclear disk safe, along with the other things traitors are sent to steal: the antique laser, the spare ID, the medal and the jetpack. The spare ID's safe code goes to the Captain, or to an acting captain from the chain of command when there's no Captain. In /tg/ cargo approves its own orders; SS3D's Command approval of big orders (CAP4) is SS3D's design, not /tg/'s. Every department depends on them for authority (access, alerts, evac); they depend on Security to protect them and the disk. **Finding:** in SS3D today the Captain can approve cargo orders and guard the disk, and that's all. There's no comms console, no all-channel headset, no evac call, and no placed ID console, so between emergencies the Captain has almost nothing to do.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CAP1 | Spawn as Captain: Command-access ID, headset, captain's uniform and cap, pinpointer | must | — | done | in game | `code/modules/jobs/job_types/captain.dm` `/datum/outfit/job/captain`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/captain` | Access is enumerated per `id-access.md` §5 (every department plus Bridge, Captain's Office, Change ID, EVA; no Armory until Decision 7 lands). /tg/'s gold ID carries every station access, Armory included, and the Captain spawns with a mindshield. The pinpointer isn't in the /tg/ outfit: it's mapped in the Captain's area and in the HoS locker (CAP3). The Captain and Assistant share the generic `PDA` and `IDCard` assets, a stand-in until job cards exist |
| CAP2 | Hold or hide the nuclear disk | must | — | done | in game | `code/modules/antagonists/nukeop/equipment/nuclear_authentication_disk.dm` `/obj/item/disk/nuclear` | Same as C1. /tg/ maps the disk in the Captain's office. In a station round the disk is also a traitor steal target (`code/game/gamemodes/objective_items.dm` `/datum/objective_item/steal/nukedisc`, CAP10) |
| CAP3 | Find the disk again with the pinpointer | expected | — | done | in game | `code/modules/antagonists/nukeop/equipment/pinpointer.dm` `/obj/item/pinpointer/nuke` | Same as C2 (M14). /tg/ has one mapped pinpointer (MetaStation) and one in the HoS locker (`closets/secure/security.dm` `/obj/structure/closet/secure_closet/hos`) |
| CAP4 | Approve or deny cargo orders over the threshold at the ordering console | expected | — | done | in game | not in /tg/: `code/modules/cargo/orderconsole.dm` `/obj/machinery/computer/cargo` `ui_act("approve")` | ⚑ /tg/: there's no price threshold and no Command approval; whoever runs the supply console approves requests from request consoles, and departments can pay from their own budgets. `CargoConsoleController.HasApprovalAccess` checks the catalog's approval access (Command), which is SS3D's design (cargo.md §3). At MVP2 the Captain is the only Command ID, so every big order waits on them. Needs a map with a cargo bay (S7) Decision 16 follows /tg/: Cargo approves, the crew requests; changes this row when the code follows `cargo.md` §3. |
| CAP5 | Make a station announcement from the communications console | expected | S4 | partial | in game (`ClassicComputers` mesh, as the cargo console); SS3D-Art `consoles`, screen `consolecmd` | `code/game/machinery/computer/communications.dm` `/obj/machinery/computer/communications` `make_announcement` | Same as C4. /tg/ lets only a Captain-access login make a priority announcement (`authenticated_as_silicon_or_captain`); other heads can log in for evac and messages. Anyone can type `/announce` today (`StationAlerts` isn't CodeOnly); there's no console and no Command gate |
| CAP6 | Call, and recall, the evacuation shuttle | must | S6 | missing | in game (computer mesh); SS3D-Art `consoles` | `communications.dm` `ui_act("callShuttle")` → `SSshuttle.requestEvac`; console `req_access = list(ACCESS_COMMAND)` | Decision 5 (Command only, plus automatic call on crew deaths) matches /tg/. `round-end.md` §3 still lets anyone call; the owner edits it |
| CAP7 | Hear and talk on every department channel (master-key headset) | expected | S4 | missing | — | `code/game/objects/items/devices/radio/headset.dm` `/obj/item/radio/headset/heads/captain`; `code/game/objects/items/devices/radio/encryptionkey.dm` `/obj/item/encryptionkey/heads/captain` | The `Command` channel asset exists but isn't in compose; only Engineering and Security are, and to everyone. Without it, the Captain can't coordinate departments, which is their actual job at MVP2 |
| CAP8 | Grant or revoke a crew member's access at the ID console | expected | S1 | partial | in game (computer mesh); SS3D-Art `consoles` | `code/modules/modular_computers/file_system/programs/card.dm` `/datum/computer_file/program/card_mod` on `/obj/machinery/modular_computer/preset/id` | `IdConsoleController` grants and revokes levels behind Change ID and logs it (`id-access.md` §7), but no prefab or scene places it ("debug ID console"). /tg/ gates it on `ACCESS_CHANGE_IDS` (Captain, HoP). At MVP2 the Captain is the only Change ID holder, so this is how an Assistant gets more access (AST8). The cheap part: the code exists |
| CAP9 | ⚑ Carry a self-defence weapon: flash in the bag, disabler in the locker | expected | S5 | missing | SS3D-Art `flash`, `disabler`, `captainslasergun` | `captain.dm` `/datum/outfit/job/captain` (`/obj/item/melee/baton/telescopic/gold`); `closets/secure/security.dm` `/obj/structure/closet/secure_closet/captains` (`/obj/item/gun/energy/e_gun`, flash); `code/modules/projectiles/guns/energy/laser.dm` `/obj/item/gun/energy/laser/captain` | ⚑ /tg/: the Captain carries a telescopic baton in the bag and keeps an energy gun and a flash in the locker; the antique laser sits in a display case as a steal target. The flash comes with SEC8. The antique laser is on the Nuke Ops Later list |
| CAP10 | ⚑ Be a target: the Captain's ID, gun and disk are traitor steal objectives | expected | S5 | missing | — | `code/game/gamemodes/objective_items.dm` `/datum/objective_item/steal/caplaser`, `/traitor/captain_spare`, `/nukedisc`, `/capmedal`, `/jetpack` | ⚑ /tg/: the target is the Captain's **spare** ID in its safe, not the worn ID, alongside the antique laser, medal of captaincy and jetpack. `objectives.md` §4 already names "a head's ID" as a steal target. This gives the Captain a reason to guard their office during a traitor round |
| CAP11 | ⚑ Set the station alert level (green / blue / red) | later | MVP3 | partial | — | `communications.dm` `ui_act("changeSecurityLevel")`; `code/modules/security_levels/keycard_authentication.dm` `/obj/machinery/keycard_auth` | ⚑ /tg/: the comms console only sets green or blue (Captain access); red takes two heads swiping keycard authentication devices at once, so it can't happen with one head. Same as U27: an announcement only, no alert state or lighting |
| CAP12 | Door remote, spare ID safe, medals, captain's stamp | later | MVP3 | partial | in game `StampCaptain`; SS3D-Art `captainsmedals`, `displaycase` | `code/game/objects/items/tools/control_wand.dm` `/obj/item/door_remote/captain`; `code/game/objects/structures/secure_safe.dm` `/obj/structure/secure_safe/caps_spare`; `code/game/objects/items/storage/lockbox.dm` `/obj/item/storage/lockbox/medal`; `code/modules/paperwork/stamps.dm` `/obj/item/stamp/head/captain` | Stamps already work on paper and on cargo slips ([paper](../architecture/systems/paper.md)). The door remote is on the Nuke Ops Later list |
| CAP13 | Acting captain: with no Captain, the next head in the chain of command gets the spare ID safe code; with no heads, anyone can request it at the comms console | expected | S1 | missing | — | `code/controllers/subsystem/job.dm` `chain_of_command`, `promote_to_captain`; `communications.dm` `ui_act("requestSafeCodes")` | At MVP2 the Captain is the only Command ID: a round without one leaves cargo approval (CAP4), evac (CAP6) and the ID console (CAP8) with nobody. /tg/'s answer is the spare ID in a coded safe. Needs the safe and the spare card |
| CAP14 | Keycard authentication: two heads swipe together for red alert or emergency maintenance access | later | MVP3 | missing | none | `keycard_authentication.dm` `/obj/machinery/keycard_auth` | (proposed) Only meaningful once MVP3 brings a second head. Also grants the janitor's key ring a department's access (JAN18) |

### Security Officer

**Core loop.** A /tg/ officer patrols, sometimes posted to one department (`depsec` start landmarks), answers radio calls about crimes, and runs the arrest chain: stun (disabler, flash, the stun baton from the security belt in their locker), cuff, search and take contraband, walk the prisoner to the brig, lock them in a cell, and set the cell's door timer so it lets them out when the time is up. They log the arrest in security records, and the Security HUD shows everyone's wanted status. Lethal weapons stay in the armory with the Warden and HoS. They depend on the crew to report crimes over the radio and on Medical to patch up whoever got hurt in the arrest; the crew depend on them to stop the traitor. **Finding:** without a Traitor (S5) and handcuffs, a station-round officer has no arrest to make and nothing to do between emergencies; today the job is a Nuke Ops defender only. The arrest chain is the whole of S5 for this job.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| SEC1 | ⚑ Spawn geared: pistol, stun baton, armor vest, helmet, security glasses, security headset and ID | must | — | done | in game | `code/modules/jobs/job_types/security_officer.dm` `/datum/outfit/job/security`; `closets/secure/security.dm` `/obj/structure/closet/secure_closet/security/sec` | ⚑ /tg/: the officer spawns with a disabler, handcuffs, a flash, an evidence bag, armor, helmet, security headset and a mindshield. No ballistic pistol. The stun baton (in a full security belt) and the HUD sunglasses come from their locker. SS3D also gives brute and burn patches. Missing against /tg/: flash (SEC8), handcuffs (SEC3), disabler (SEC9) Decision 17: the /tg/ kit for the station round, after Playtest 1. |
| SEC2 | Knock a suspect down with the stun baton | must | MVP1 (C8) | partial | in game | `code/game/objects/items/weaponry/melee/baton.dm` `/obj/item/melee/baton/security` | Same as C8, awaits the owner's hand test. /tg/: 60 stamina damage and a 5 s knockdown per hit, 2.5 s cooldown; two hits stamina-crit |
| SEC3 | Handcuff a downed or stunned suspect | must | S5 | missing | SS3D-Art `handcuffs`, `cablerestraints` | `code/game/objects/items/handcuffs.dm` `/obj/item/restraints/handcuffs` | Same as C7 and U9. Decision 6: cuffs replace the Alt+click grab restraint, as in /tg/. Cuffing is a 4 s action that the target can interrupt by moving away, so a standing suspect can be cuffed too. The Restrained alert sprite already exists (`MainHudSubSystem`) |
| SEC4 | Lead or drag a cuffed prisoner; they can't use their hands and can struggle free over time | must | S5 | partial | — | `handcuffs.dm` `breakouttime = 1 MINUTES`; `code/datums/elements/strippable.dm` | Dragging is done (U7). The cuffed state (no hands, breakout, uncuff) comes with SEC3. /tg/'s breakout takes 1 minute of resisting |
| SEC5 | Search a suspect and take contraband | must | — | done | — | `code/datums/elements/strippable.dm` `/datum/element/strippable` | Same as U8. `inventory-storage.md` §C: taking from a restrained character is quick |
| SEC6 | Lock a prisoner in a brig cell | must | S5 | partial | in game (airlocks); SS3D-Art `windoor` | `code/game/machinery/doors/windowdoor.dm` `/obj/machinery/door/window/brigdoor`; `code/game/machinery/doors/brigdoors.dm` `/obj/machinery/status_display/door_timer` | Doors already keep to their room's access, so a cell door with Security access holds anyone without it. Needs a mapped brig on the MVP2 station; I didn't verify that one exists. In /tg/ any officer sets the cell timer (WRD1) |
| SEC7 | Talk on the Security radio channel, closed to non-Security headsets | must | S4 | partial | — | `headset.dm` `/obj/item/radio/headset/headset_sec` | Same as U14. Today anyone can pick Security in Tab compose. Crime reports reach officers here |
| SEC8 | Blind or stun with a flash | expected | S5 | missing | SS3D-Art `flash` | `code/modules/assembly/flash.dm` `/obj/item/assembly/flash/handheld` | Same as C9. Also in the Captain's locker (CAP9). Security sunglasses protect from it |
| SEC9 | Ranged non-lethal: disabler, or the taser | expected | S5 | partial | in game `taser`; SS3D-Art `disabler` | `code/modules/projectiles/guns/energy/stun.dm` `/obj/item/gun/energy/disabler` | The taser exists ([combat](../architecture/systems/combat.md)) but was taken out of the kit for the stun baton. /tg/ issues the disabler at spawn, in the vest's suit storage; its taser exists but isn't issued |
| SEC10 | Security belt holding the baton and two pairs of cuffs | expected | S5 | missing | none (only the engineering `Toolbelt` is in game) | `code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/security/full` | /tg/'s full belt holds a stun baton, one pair of cuffs, a flash, a flashbang and pepper spray, one per officer locker. Without one the baton rides in the backpack |
| SEC11 | ⚑ Spare magazine; armory with lethal guns | expected | MVP1 (C6, C10) | missing | in game M4; SS3D-Art shotguns, `lasercarbine` | `closets/secure/security.dm` `/obj/structure/closet/secure_closet/armory1` and siblings | ⚑ /tg/: officers carry no ballistic sidearm, so there's no spare magazine; lethals (laser guns, riot and combat shotguns, energy guns) stay in the armory behind Armory access. Same as C6 and C10 (M1c). Decision 7 moves Armory access to Warden, HoS and Captain after Playtest 1 |
| SEC12 | ⚑ Identify a suspect: examine reads the name on their ID | expected | — | done | — | `code/modules/mob/living/carbon/human/human_helpers.dm` `get_visible_name` | ⚑ /tg/: a visible face wins; a mismatched ID shows as "Face (as ID name)", and only a covered face lets a stolen ID pass. `examine.md` §5: "Identity if presenting an ID" |
| SEC13 | Mark someone wanted; Security HUD shows it | later | MVP3 | missing | in game security glasses (no HUD) | `code/game/machinery/computer/records/security.dm` `/obj/machinery/computer/records/security`; `code/modules/clothing/glasses/hud.dm` `/obj/item/clothing/glasses/hud/security` | See WRD4. In /tg/ an officer wearing the HUD can also set the status by examining someone. Criminal records are on the Nuke Ops Later list |
| SEC14 | Security HUD glasses: see each person's job icon and wanted status at a glance | expected | MVP3 | missing | in game security glasses (no HUD) | `hud.dm` `/obj/item/clothing/glasses/hud/security/sunglasses` | (proposed) In every /tg/ officer locker; the glasses SS3D gives today have no HUD. Pairs with SEC13 |
| SEC15 | Department posting: an officer is assigned to Engineering, Medical, Science or Supply, spawns there with that channel's key and armband | later | MVP4 | missing | — | `security_officer.dm` (`depsec` start landmarks); `closets/secure/security.dm` `/obj/structure/closet/secure_closet/security/engine` etc. | (proposed) Only useful with more officers than MVP2's one or two |

### Station Engineer

**Core loop.** In /tg/ the job text is "Start the Supermatter, wire the solars, repair station hull and wiring damage" (`code/modules/jobs/job_types/station_engineer.dm`). The station starts on its SMES units: `smes/engineering` holds 50 MJ and outputs 90 kW, about ten minutes each. In that time engineers start the supermatter (switch on the emitters, fill the cooling loop with nitrogen, set its pumps and filter) and set the solar arrays tracking. PACMAN generators are only backup. The rest of the shift is repairs: random events (grid check, electrical storm, space dust and meteor waves, vent clogs), sabotage and combat damage, while someone watches that the crystal doesn't delaminate. Decision 8 gives SS3D's MVP2 a smaller opener: a partly charged SMES, generators that burn fuel sheets, and solars. The supermatter is decision 13 at MVP3. In SS3D today an engineer can seal breaches, rebuild walls and floors, refill rooms through air alarms, swap bulbs and toggle APC breakers. All of that responds to damage someone else caused, and power asks nothing of them. `classic-ministation` starts its three PACMAN generators **off** and its two SMES **charged** (100 kWh each). At prefab ratings (about 0.2–0.5 kW per vent, airlock or vendor), the SMES alone should carry the station for hours, so the generators never matter. This is an estimate from prefab values, not a measured run. Once switched on, a generator burns no fuel. Cable can't be laid or cut in a round, so a blast that takes out a hull tile also deletes its cables and pipes for good. **Finding: in a round with no traitor action, the engineer has nothing to do.** Everyone depends on engineers for power and air. Engineers depend on cargo for materials (S7) and on medical when they get hurt in vacuum.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| ENG1 | Bring power online at round start: switch on the generators before the SMES drains | must | S2 | partial | in game `pacmangenerator`, `smes` | `code/modules/power/smes.dm` `/obj/machinery/power/smes/engineering`; `code/modules/power/port_gen.dm` `/obj/machinery/power/port_gen/pacman` | The PACMAN toggles on and off (`FuelPowerGenerator`, 10 kW), and the SMES has a machine panel. What's missing is the stake: the map starts the generators off, but the 200 kWh of charged SMES outlasts a shift. To make this the shift opener, start the SMES partly charged or give the station a real load. /tg/: the opener is the supermatter, the SMES drains in about ten minutes, and the PACMANs are backup; decision 8 keeps generators, SMES and solars as SS3D's MVP2 opener |
| ENG2 | Fuel a generator (load sheets; it runs dry) | expected | S7 | missing | none (no plasma or uranium sheet model; a recolour of `steelsheet` would do) | `code/modules/power/port_gen.dm` `/obj/machinery/power/port_gen/pacman` `UseFuel`, `overheat`; `code/game/objects/items/stacks/sheets/mineral.dm` `/obj/item/stack/sheet/mineral/plasma` | `electricity.md` §2 already specifies "load it with fuel sheets … until the fuel runs out". The code has a `LowFuel` blend shape but no fuel. Fuel is what makes this a recurring task and gives cargo something to deliver. /tg/ matches: up to 50 plasma sheets, one per 180 s at the lowest setting, plus a heat bar that explodes the generator if it runs too hard. The overheat is not in `electricity.md` |
| ENG3 | Set up and aim a solar array (tracker or by hand) | expected | S2 | partial | in game `solarpanel`, `solartrackingbeacon` | `code/modules/power/solar.dm` `/obj/machinery/power/solar`, `/obj/machinery/power/solar_control`; `code/modules/power/tracker.dm` `/obj/machinery/power/tracker` | `SolarPanel`, `SolarTrackingBeacon` and `SolarCycle` all ship, but `classic-ministation` has no solar array. This is map content, not code. /tg/ matches: every station map has arrays whose control console the engineers set to track |
| ENG4 | Check SMES and APC charge; flip an APC's channel breakers | must | — | done | in game `apc`, `smes` | `code/modules/power/smes.dm` `/obj/machinery/power/smes` `ui_act`; `code/modules/power/apc/apc_main.dm` `/obj/machinery/power/apc` `process` | ⚑ Machine panels for the APC (breakers, cell) and the SMES. Load shedding goes Equipment, then Environment, then Lighting, as `electricity.md` §4 specifies. /tg/: Lighting sheds before Environment (`APC_CHANNEL_LIGHT_TRESHOLD`), so a failing room goes dark while its air keeps running |
| ENG5 | Lay cable with a coil; cut it with wirecutters | must | S7 | missing | in game `cables`, ElectricalCable item | `code/modules/power/cable.dm` `/obj/item/stack/cable_coil` `place_turf`; `/obj/structure/cable` `wirecutter_act` | `electricity.md` §3 and §6 make cable a real object you lay and cut, and the Engineer's role text says "lays cable", but the coil in their belt has no interaction. Hull holes delete underfloor cable (`structural-destruction-floors`), so after any blast the cut-off side stays off the grid for the rest of the round. This is also the cut-cable sabotage `electricity.md` example B depends on. /tg/ matches; cutting a live cable shocks you unless you wear insulated gloves (ENG16) |
| ENG6 | Repair or replace a broken APC | expected | S7 | missing | in game `apc` | `code/modules/power/apc/apc_tool_act.dm` `/obj/machinery/power/apc` `crowbar_act`; `code/game/objects/items/apc_frame.dm` `/obj/item/wallframe/apc`; `code/modules/power/apc/apc_main.dm` `/obj/item/electronics/apc` | A broken APC (`BreakableDevice`) leaves its room dark for the round; `explosives-destruction.md` §9 calls repair "a later pass". Gunfire and C4 make this common in MVP1 rounds already. /tg/ matches: pry off the broken cover, then replace the frame or the electronics |
| ENG7 | Seal a hull breach and refill the room | must | — | done | in game | `code/game/objects/items/stacks/tiles/tile_iron.dm` `/obj/item/stack/tile/iron`; `code/modules/atmospherics/machinery/air_alarm/air_alarm_modes.dm` `/datum/air_alarm_mode/refill` | Same as C11 and C12 |
| ENG8 | Rebuild walls, windows and floors from sheets and tiles | must | — | done | in game `steelsheet`, `glasssheet` | `code/game/objects/structures/girders.dm` `/obj/structure/girder`; `code/game/objects/items/stacks/sheets/sheet_types.dm` `/obj/item/stack/sheet/iron` | Construction MVP1. The recipe browser is C14 (partial). /tg/ engineers also spawn with a loaded RCD (`/obj/item/construction/rcd/loaded`), which SS3D doesn't have |
| ENG9 | Replace broken light bulbs | expected | — | done | in game `lights` | `code/modules/power/lighting/light.dm` `/obj/machinery/light`; `code/game/objects/items/devices/lightreplacer.dm` `/obj/item/lightreplacer` | Spares in the YouTool vendor. The light replacer is `later` |
| ENG10 | Re-lay a cut gas pipe | expected | S7 | missing | in game `atmosphericpipes` | `code/game/machinery/pipe/construction.dm` `/obj/item/pipe`; `code/game/objects/items/rcd/RPD.dm` `/obj/item/pipe_dispenser` | Same failure as ENG5 for air: a hull hole deletes the supply line and the rooms past it can't be refilled. `atmospherics.md` §8 describes the repair (cut the segment out, weld a new one in). Shared with ATM5. /tg/ does the same job with a wrench: unwrench the segment, then place a new pipe from the RPD and wrench it down. There's no welding step |
| ENG11 | Engineering headset and channel; Engineering access | must | S4 | partial | in game `Headset` (department recolour) | `code/game/objects/items/devices/radio/headset.dm` `/obj/item/radio/headset/headset_eng`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/station_engineer` | Access is done. An Engineering channel asset exists, but the Engineer spawns with the generic `Headset` and headset gating is data only (U14) |
| ENG12 | Magboots and an EVA suit for outside hull work | expected | S2 | missing | magboots: in game (`SyndicateMagboots` to recolour); suit: none | `code/modules/clothing/shoes/magboots.dm` `/obj/item/clothing/shoes/magboots`; `code/game/machinery/suit_storage_unit.dm` `/obj/machinery/suit_storage_unit/engine` | The EVA gear plan promised "Engineers get recoloured magboots when M0 adds the role". The role exists, but its loadout has no magboots. Crew EVA suits are waiting for art. /tg/ keeps these in Engineering's suit storage units (an engineering MODsuit with magboots built in), not in the spawn loadout |
| ENG13 | See which rooms lack power from a console | expected | MVP3 | missing | SS3D-Art `consoles` | `code/modules/power/monitor.dm` `/obj/machinery/computer/monitor` | The Map Editor's Power view (`PowerProblemAnalyzer`) already computes this, but only admins can see it. An in-round console could reuse it. `electricity.md` §6 defers a network panel to `hacking-interface.md`. /tg/'s power monitor lists every APC's area, charge and channel state |
| ENG14 | Station events that make work during a quiet shift (meteor swarm, breaker flip, gas leak, grid check) | expected | S2 | missing | — | `code/modules/events/grid_check.dm` `/datum/round_event_control/grid_check`; `code/modules/events/dust.dm` `/datum/round_event_control/space_dust`; `code/modules/events/electrical_storm.dm`; `code/modules/events/vent_clog.dm` | Decision 8 picks three events; `round-config.md` §8 now specifies them (APC breaker trip, gas leak, small meteor). /tg/ has no single-APC breaker trip (grid check cuts every APC for 1–4 minutes) and no gas-leak event. Its small breach is space dust. Decision 8 stands |
| ENG15 | See underfloor cable and pipe with a T-ray scanner | expected | S7 | missing | SS3D-Art `trayscanner` | `code/game/objects/items/devices/scanners/t_scanner.dm` `/obj/item/t_scanner` | In every /tg/ engineer's pocket. It's how you find a cut run under intact floor before you pry up tiles. Pairs with ENG5 and ENG10 |
| ENG16 | Live cable and powered machines shock; insulated gloves protect | expected | S7 | missing | in game `GloveInsulated` | `code/modules/power/cable.dm` `/obj/structure/cable` `wirecutter_act` (`shock`); `code/modules/clothing/gloves/insulated.dm` `/obj/item/clothing/gloves/color/yellow` | `electricity.md` §6 designs the shock. /tg/ engineers spawn in insulated gloves, and cutting live cable without them shocks you. Gives the gloves a reason to exist and makes cable sabotage risky |

### Medical Doctor

**Core loop.** /tg/'s job text is "Save lives, run around the station looking for victims, scan everyone in sight" (`code/modules/jobs/job_types/medical_doctor.dm`). In a quiet /tg/ shift the Doctor watches the crew monitor for suit-sensor alerts and treats walk-ins with medkit patches, pills and gauze. They operate on wounds, broken bones and failing organs (they spawn holding a surgery kit). They also bring back the dead: heal the body until it's under the defib damage limit, then defibrillate, or do revival surgery. /tg/ has no cloning. A corpse starts to rot six minutes after death unless it's kept cold or in a morgue tray or body bag, so fetching and storing bodies is part of the job. In SS3D the treatment itself is deep: a live health scan; patches, gauze and dressings; splints, transfusion, antitoxin, oxygen and CPR from the medkit; a defibrillator; and dragging a patient back to medbay. All of it needs an emergency to start. Nothing tells the Doctor someone is hurt except radio and chance. With no rot, no corpse can be lost by waiting, and medbay's cryotube and chem dispenser on `classic-ministation` are set dressing. **Finding: between fights the Doctor waits for a radio call.** Decision 9 fixes this with a medical HUD at MVP2 and the crew monitor at MVP3. Everyone depends on the Doctor after combat, breaches and blasts. The Doctor depends on dragging (U7), on Security to stop the attacker, and on Engineering for medbay's power and air.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| DOC1 | Scan a patient with a health analyzer | must | — | done | in game `healthscanner` | `code/game/objects/items/devices/scanners/health_analyzer.dm` `/obj/item/healthanalyzer`, `/proc/healthscan` | Same as C16 |
| DOC2 | Treat brute and burn; stop bleeding | must | — | done | in game `medicalpatches`, `gauze`, `medkits` | `code/game/objects/items/stacks/medical.dm` `/obj/item/stack/medical/bruise_pack`, `/obj/item/stack/medical/ointment`, `/obj/item/stack/medical/wrap/gauze` | Same as C17 and C18 |
| DOC3 | Systemic treatment: splint, blood transfusion, antitoxin, oxygen, CPR | expected | — | done | in game `medkits` | `code/game/objects/items/stacks/medical.dm` `/obj/item/stack/medical/wrap/gauze` (splints fractures); `code/game/machinery/iv_drip.dm` `/obj/machinery/iv_drip`; `code/modules/reagents/reagent_containers/blood_pack.dm` `/obj/item/reagent_containers/blood`; `code/modules/mob/living/carbon/human/human.dm` `do_cpr` | Health Phase 5; all of these come from the medkit. There's no separate blood-bag item yet. /tg/ transfuses from a blood pack hung on an IV drip, restocked from medbay's blood fridge |
| DOC4 | Defibrillate inside the window | must | — | done | in game `portabledefibrillator` | `code/game/objects/items/tools/medical/defib.dm` `/obj/item/defibrillator`; `code/modules/mob/living/carbon/carbon.dm` `can_defib`; `code/game/machinery/defibrillator_mount.dm` | ⚑ Same as C19. `death-cloning-respawn.md` §3 gives the defib a battery and a wall dock; the code has neither. Not needed for MVP2. /tg/: there's no fixed window. The defib fails while brute or burn is 180 or more, or while the heart or brain has failed (organs decay after death), so the Doctor heals the corpse first and then shocks it |
| DOC5 | Drag a patient or body back to medbay | must | — | done | — | `code/game/atoms_movable.dm` `/atom/movable/proc/start_pulling` | Same as U7. /tg/ also has the fireman carry |
| DOC6 | Lay a patient on a medical bed to work on them | expected | S3 | partial | in game beds, `sleeperbed`; SS3D-Art `rollerbed` | `code/game/objects/structures/beds_chairs/bed.dm` `/obj/structure/bed/medical`; `code/game/objects/buckling.dm` `buckle_mob`; `code/game/machinery/stasis.dm` `/obj/machinery/stasis` | Same blocker as U23: `SitInteraction` exists, but no prefab has a `SeatAnchor`. A downed patient keeps crawling away. /tg/ medbays use stasis beds, which also pause bleeding and organ decay |
| DOC7 | Find the injured: crew monitor console reading suit sensors | expected | MVP3 | missing | SS3D-Art `consoles` (+ `consolecrewmonitor` screen video) | `code/game/machinery/computer/crew.dm` `/obj/machinery/computer/crew`, `/datum/crewmonitor`; `code/modules/clothing/under/_under.dm` `sensor_mode` | Decision 9: medical HUD (DOC8) at MVP2, the crew monitor at MVP3 showing name, status and room without coordinates. /tg/ shows the room name only at the tracking sensor level. Each jumpsuit spawns on a random level (off, alive, vitals or tracking) that the wearer can change. This row's S3 gate conflicts with decision 9's MVP3 (see Changes) Gate follows Decision 9. |
| DOC8 | Medical HUD: see who is hurt at a glance | expected | S3 | missing | none (the Security HUD is in game and could be recoloured) | `code/modules/clothing/glasses/hud.dm` `/obj/item/clothing/glasses/hud/health` | `examine.md` names a medical HUD (healthy, injured, critical, dead) as the first gear to add examine lines. Cheap, and sends the Doctor out walking the halls. Decision 9 puts it at MVP2. /tg/ keeps one in each doctor's locker (`secure_closet/medical3`) and shows a health bar and a status icon over every crew member |
| DOC9 | Medbay access, Medical headset and channel | must | S4 | partial | in game `Headset` (department recolour) | `code/game/objects/items/devices/radio/headset.dm` `/obj/item/radio/headset/headset_med`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/medical_doctor` | As ENG11: the channel exists, but the Doctor wears the generic `Headset` and gating is U14. "Medic!" on the Medical channel is the Doctor's main way in to the action |
| DOC10 | Restock supplies from a medical vendor | expected | S3 | missing | in game `vendingmachines` (`NanoMed`, `NanoMedPlus` meshes) | `code/modules/vending/medical.dm` `/obj/machinery/vending/medical`; `code/modules/vending/medical_wall.dm` `/obj/machinery/vending/wallmed` | The Doctor spawns with one medkit and three patches, and lockers keep no contents in station templates, so medbay runs out after the first fight. A NanoMed reuses the vending panel. /tg/ matches: a NanoMedPlus in medbay and NanoMed wall units around the station |
| DOC11 | Emergency medipen; painkiller and stimulant | expected | MVP3 | missing | SS3D-Art `hypospray`, `syringe`, `pills`; no medipen model | `code/modules/reagents/reagent_containers/hypospray.dm` `/obj/item/reagent_containers/hypospray/medipen` | Same as C20. `health.md` §6 designs painkillers and stimulants, but injected medicine needs the bloodstream (CHM4). In /tg/ every survival box has an epinephrine medipen |
| DOC12 | Bag a corpse; store it in the morgue | later | MVP3 | missing | SS3D-Art `bodybag`, `morguetray` | `code/game/objects/items/tools/medical/bodybag.dm` `/obj/item/bodybag`; `code/game/objects/structures/morgue.dm` `/obj/structure/bodycontainer/morgue`; `code/datums/components/rot.dm` `/datum/component/rot` | ⚑ SS3D bodies don't rot, so a morgue is only storage. It matters once cloning exists or a paramedic carries bodies. /tg/: corpses rot six minutes after death (`attach_rot`) and make nearby crew sick unless they're bagged, refrigerated or in vacuum. The morgue has that job, not cloning |
| DOC13 | Clone a dead crew member | dropped | — | missing | none (no cloning pod model; SS3D-Art has only the `consolecloning` screen video) | not in /tg/ | ⚑ MVP2 keeps cloning thin or deferred (the dotted edge). `death-cloning-respawn.md` §4–§5 specifies DNA records, biomass and the fabricator job pattern. Respawn is off by default, so in MVP2 the defib is the only way back. /tg/: cloning was removed. The dead come back through the defib, revival surgery (`code/modules/surgery/operations/operation_revival.dm`) or strange reagent. If the body can't be saved, the brain goes into a cyborg or a new body Dropped 2026-12-01 (Decision 18): /tg/ removed cloning. |
| DOC14 | Operate on a patient: fix a broken bone, internal bleeding or a failed organ on an operating table | expected | MVP3 | missing | SS3D-Art `surgicaltools`, `operationtable` | `code/modules/surgery/operations/operation_bone_repair.dm`, `operation_organ_repair.dm`; `code/game/objects/structures/tables_racks.dm` `/obj/structure/table/optable` | Surgery is core /tg/ Doctor work: the Doctor spawns holding a surgery kit, and severe wounds and revival need it. `surgery.md` is designed but on the Later list Accepted 2026-12-01 (Decision 18). |

Not rows: decision 12 sets the healing cryo pod (/tg/'s `code/modules/atmospherics/machinery/components/unary_devices/cryo.dm` `/obj/machinery/cryo_cell`) at MVP3 with chemistry. `cryogenics.md`'s leave-the-round machine is renamed cryostorage. Surgery now has a proposed row (DOC14) because /tg/ makes it part of the Doctor's routine.

### Cargo Technician

**Core loop.** The tech watches the Supply channel and the console for requests, orders packs and waits for each crate to arrive. In /tg/ crates come on the supply shuttle (60 s each way); SS3D's first pass lands them on a cargo pad. Then they check the manifest against the contents, stamp it, drag the crate to the department that asked, and, in /tg/, send correctly stamped manifests back on the shuttle for credits. Every department depends on cargo for spare parts, oxygen, armor and medicine. In SS3D, Cargo depends on Command to approve anything over 500 credits (cargo.md §3). /tg/ has no such gate: cargo approves the crew's requests itself, and departments can pay from their own budgets. Cargo depends on the crew to tell it what they need. **Finding: the loop runs dry within the first ten minutes.** The budget is 3000 credits plus a 150 stipend every 5 minutes, about 3600 over a 20-minute shift. That's 6–8 packs. Once it's spent, or nobody asks for anything, the tech has nothing to do. /tg/ fills the gap with exports on the supply shuttle, bounties, mail delivery, and the miners' and bitrunners' loot. **MVP2 needs one source of income the tech can earn**, and the smallest is an export pad (CGO10, Decision 10). Bounties wait for MVP3 and mining for MVP4.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CGO1 | Join as Cargo Technician: Cargo + Maintenance access, cargo jumpsuit, headset, spawn in the cargo bay | must | S7 | missing | in game `Headset`, lobby icon `CargoTechnician.png`; none for a cargo jumpsuit (a texture recolor of the in-game jumpsuit mesh) | `code/modules/jobs/job_types/cargo_technician.dm` `/datum/outfit/job/cargo_tech`; `id_trim/jobs.dm` `/datum/id_trim/job/cargo_technician` | `JobRoster` lists the job with no role asset (`Assets/Content/Data/Roles/` has none). `AccessLevel.Cargo` and the `cargo` area default exist. /tg/ access: Cargo, Shipping, Maintenance, Budget, Mineral Storeroom. The kit adds a boxcutter and a universal scanner in hand (CGO11) |
| CGO2 | ⚑ A cargo bay on a station map: console, pad, a stamp set and spare crates | must | S7 | missing | in game (`CargoOrderingConsole`, `CargoPad`, `SupplyCrate`, `StampAccepted`/`StampDenied`) | `orderconsole.dm` `/obj/machinery/computer/cargo`; `code/modules/shuttle/mobile_port/variants/supply.dm` `/obj/docking_port/mobile/supply` | ⚑ /tg/: crates arrive on the supply shuttle docking at the cargo bay, not on a pad; the express console's drop pods (`code/modules/cargo/expressconsole.dm`) are an upgrade. The pad is cargo's first-pass stand-in (Decision 10). Cargo-first-pass status: "no station map has a cargo bay". All the parts are in the map editor catalog |
| CGO3 | Order a pack at the console against the shared budget | must | — | done | in game | `orderconsole.dm` `/obj/machinery/computer/cargo` `add_item`; `code/modules/cargo/packs/` | 12 packs, 3000 start, 150 per 300 s stipend, 60 s delivery (`SupplyCatalog.asset`). Ordering isn't access-gated. /tg/'s supply console sits inside the cargo office; the crew use request consoles (CGO5) |
| CGO4 | Orders over the threshold wait for approval at the console | must | — | done | — | not in /tg/: `orderconsole.dm` `ui_act("approve")` approves requests, with no threshold | ⚑ /tg/: no price threshold and no Command approval; the supply console approves or denies the request list, and the QM leads cargo. Approval takes Command access until a Quartermaster exists (QM1). A pending order is announced on the Supply channel, as in /tg/ (`aas_config_announce` to `RADIO_CHANNEL_SUPPLY`) Decision 16 follows /tg/: Cargo approves, the crew requests; changes this row when the code follows `cargo.md` §3. |
| CGO5 | Order on someone's behalf: recipient (and reason) on the order and the crate label | expected | S7 | missing | — | `orderconsole.dm` `/obj/machinery/computer/cargo/request` (reason prompt, orderer, department budget); `code/modules/cargo/order.dm` `/datum/supply_order` | /tg/ backs the row: a request records the orderer, their job and a reason, and the crate and manifest name them. The label and the slip name the **orderer**. When the tech orders for Medical, the crate reads "ordered by" the tech, and the signing bonus only pays if the tech signs. A "for" field fixes delivery and the signing bonus |
| CGO6 | Receive the crate: lid by hand, wooden crate with a crowbar, secure crate with an ID | must | — | done | in game `crates` (Eiko's crates.blend) | `code/game/objects/structures/crates_lockers/crates/large.dm` `/obj/structure/closet/crate/large`; `crates/secure.dm` `/obj/structure/closet/crate/secure` | See U29. Effort D8 follows /tg/ over cargo.md §5's crowbar-for-everything; owner confirmation still pending there |
| CGO7 | Deliver: drag the crate through the station to the department | must | — | done | — | `code/game/atoms_movable.dm` `start_pulling` | Dragging covered by U7/U29. Hand truck is a later pass (cargo.md §5) |
| CGO8 | Paperwork: check the slip, stamp APPROVED/DENIED, recipient signs, hand in for credits | expected | — | done | in game stamps (`StampAccepted`, `StampDenied`, `StampQM`) | `order.dm` `/obj/item/paper/fluff/jobs/cargo/manifest`; `code/modules/cargo/exports/manifest.dm` `/datum/export/manifest_correct` | /tg/'s manifest loop, the owner's pick (cargo-slip-loop decision). In /tg/ stamped manifests go back on the shuttle; correct ones pay, wrong ones cost. SS3D hands them in at the console. It is today's only player-driven income |
| CGO9 | Supply radio: hear pending orders, take requests from the crew | expected | S4 | partial | in game `Headset` | `headset.dm` `/obj/item/radio/headset/headset_cargo` | `Supply.asset` channel exists and the console speaks on it (`SendDeviceRadio`). The headset requirement waits for S4 gating (U14). There's no cargo headset prefab, only the generic one |
| CGO10 | ⚑ Sell: put goods in a crate on an export pad, credits post to the ledger | expected | S7 | missing | in game (reuse `CargoPad`, `SupplyCrate`) | `code/modules/cargo/exports.dm`; `code/modules/cargo/exports/` (86 `/datum/export` types) | Decision 10: a pad until the cargo shuttle exists. /tg/ sells everything loaded on the supply shuttle when it leaves; its export table is a ready source for the first price list (scrap, sheets, salvaged parts). Without it the tech has nothing to do once the budget is spent (see Core loop) |
| CGO11 | Appraisal tool: read an item's sale price | expected | S7 | missing | none | `code/modules/cargo/universal_scanner.dm` `/obj/item/universal_scanner` (export scan mode) | /tg/ puts it in every tech's hand at spawn. With Decision 10 putting exports at MVP2, see Changes. If the pad or console shows the price, the tool can wait Owner 2026-12-01: moved up with exports at MVP2 (Decision 19). |
| CGO12 | ⚑ Bounties: a console lists requested goods; crate them up for a bonus | later | MVP3 | missing | — (paper) | `code/game/machinery/civilian_bounty/bounty_machinery.dm` `/obj/machinery/computer/piratepad_control/civilian`, `/obj/machinery/piratepad/civilian`; `code/modules/cargo/bounties/` | ⚑ /tg/: bounties are civilian, per job: any crew member picks one at the bounty console and ships it from the bounty pad for personal pay. They aren't a cargo-only loop. Not in cargo.md. Needs exports first |
| CGO13 | Cargo shuttle round trip (call, load, return) | later | MVP3 | missing | — | `supply.dm` `/obj/docking_port/mobile/supply` (`callTime = 60 SECONDS`); `orderconsole.dm` `ui_act("send")` | cargo.md §6. Waits for the shuttle framework (MVP2 S6 only builds thin evac) |
| CGO14 | Salvage: bring back ore and wrecks to sell | later | MVP4 | missing | SS3D-Art `pickaxe`, `miningdrill`, `orecrate`, `oreredemptionmachine` | `code/modules/jobs/job_types/shaft_miner.dm`; `code/modules/mining/machine_redemption.dm` `/obj/machinery/mineral/ore_redemption` | /tg/: Shaft Miners mine Lavaland or the Icemoon and feed ore to the redemption machine for materials and mining points; it isn't sold through cargo. cargo.md §8: mining is its own design |
| CGO15 | Mail: sort the mail crate that arrives with the shuttle and deliver letters and parcels to the crew | later | MVP3 | missing | — | `code/game/objects/items/mail.dm` `/obj/item/mail`, `/obj/structure/closet/crate/mail` | (proposed) A /tg/ tech's between-orders chore that sends them around the station. Needs the cargo shuttle (CGO13) or a pad stand-in |
| CGO16 | Department orders: a head's console orders a free pack for their department on a cooldown, and cargo delivers it | later | MVP3 | missing | — | `code/modules/modular_computers/file_system/programs/dept_order.dm` `/datum/computer_file/program/department_order` | (proposed) /tg/'s answer to cargo running dry: departments generate delivery work without spending the cargo budget |
| CGO17 | Buy privately: pay for an order from your own account | later | MVP3 | missing | — | `orderconsole.dm` `ui_act("toggleprivate")` (`self_paid`) | (proposed) Needs personal bank accounts and paychecks (`code/controllers/subsystem/economy.dm` `issue_paydays`), which SS3D doesn't have |

### Janitor

**Core loop.** In /tg/ the janitor drives the station on the janicart or pushes the janitorial cart. They mop up blood, vomit, footprints and spills, which leaves the floor wet and slippery until it dries, so they put out wet-floor signs or holographic barriers. They bag trash for the disposal chute and replace broken lights with the light replacer. Galoshes, soap, the backpack water tank and the light replacer wait in the custodial closet. Their key ring can borrow a department's access when a head grants it. Nobody depends on them directly. Everybody benefits, and other people's fights, meals and spills are where the work comes from. **Finding: in SS3D today the janitor has almost nothing to clean.** Of what the game produces:

- **Blood** decals (`BloodDecalSpawner`) are spawned on each client by `WoundVfx`. They aren't networked, so players see different splatters, and late joiners see none. They're capped at 256 and cleared at round end. Nothing can remove them.
- **Bullet holes** are sent to the clients present at impact (`CombatInteractionNetwork` observers RPC). Late joiners don't see them, and they can't be removed either.
- **Debris** sprites (`DebrisSpriteVfx`) are particles that last about 2.4 s.
- **Glass shards**: the `GlassShard` item exists, but nothing spawns it when a window or bulb breaks.
- **Gone entirely**: puddles and spills (pouring only fills containers), gibs, vomit and litter (nothing is eaten or drunk).
- **Lights** are the one real chore: a shot breaks a bulb, and an empty hand plus a spare bulb replaces it (`LightFixtureBulb`).

So the Janitor needs its mess to be real (JAN2, JAN11) before mopping means anything.

**Slipping: recommendation.** Decision 11 settles it: running onto a wet tile drops you into the Downed fall briefly; walking and galoshes are safe, as in /tg/ (`code/datums/components/wet_floor.dm`: water is `NO_SLIP_WHEN_WALKING`; galoshes give `TRAIT_NO_SLIP_WATER`). /tg/'s water slip is a 6 s knockdown (intensity 60 deciseconds); the owner's "briefly" is shorter. Without it, mopping is purely cosmetic, and the wet-floor sign and galoshes have no reason to exist. With it, a spill is a hazard, mopping trades one hazard for a shorter one, and the sign means something. That's the smallest version of the SS13 janitor loop. Build it as a surface state on the tile that puddles and mopped tiles both set. Soap, banana peels and lube then come for free with the Clown at MVP4 (Decision 3).

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| JAN1 | Join as Janitor: Service + Maintenance access, janitor jumpsuit, galoshes, headset, a janitor closet on the map | must | new slice | missing | in game `Headset`, lobby icon `Janitor.png`; none for the purple jumpsuit (texture recolor) or galoshes | `code/modules/jobs/job_types/janitor.dm` `/datum/outfit/job/janitor`; `code/game/objects/structures/crates_lockers/closets/job_closets.dm` `/obj/structure/closet/jcloset` | /tg/ access: Janitor, Service, Maintenance, Mineral Storeroom. The /tg/ outfit is jumpsuit, service headset and key ring; the galoshes are in the custodial closet with the signs, holosign projector, light replacer, soap, trash bag, water tank and janitor belt. `JobRoster` lists the job with no role asset; SS3D's `AccessLevel.Service` is enough at MVP2 |
| JAN2 | Mess persists and everyone sees the same mess: blood stays on the floor, on the server, until cleaned | must | new slice | partial | in game (splatter decal textures) | `code/game/objects/effects/decals/cleanable/blood.dm` `/obj/effect/decal/cleanable/blood` | Decision 11. /tg/ mess is a cleanable object on the turf, so it persists and everyone sees it. Blood and bullet-hole decals are client-only cosmetics here (see Core loop). Without this, nothing else in this table works |
| JAN3 | Mop: wet it in a bucket of water, mop a dirty tile clean | must | new slice | missing | SS3D-Art `mop`, `bucket` | `code/game/objects/items/mop.dm` `/obj/item/mop`; `code/game/objects/structures/janitor.dm` `/obj/structure/mop_bucket` | /tg/: mopping removes cleanables and exposes the tile to the mop's water, which wets it (JAN8). The bucket can be a `SubstanceContainer` holding water. Emptying the bucket into the in-game `Sink` stands in for a floor drain (SS3D-Art `drain`, later) |
| JAN4 | Trash bag: scoop up small loose items, empty the bag into a disposal chute | expected | new slice | partial | SS3D-Art `trashbag` | `code/game/objects/items/storage/bags.dm` `/obj/item/storage/bag/trash`; `code/modules/recycling/disposal/bin.dm` `/obj/machinery/disposal/bin` | Disposal chutes already take held items (`DisposalBin`). Missing: the bag and a scoop-many verb. Litter is thin (no wrappers, nothing gets eaten): today's trash is dropped gear, broken bulbs and empty magazines (once N2 lands) |
| JAN5 | Replace broken lights: take out the broken bulb, put in a spare | expected | — | done | in game `LightBulb`, `LightTube`, broken variants | `code/modules/power/lighting/light.dm` `/obj/machinery/light` | `LightFixtureBulb` with insert/remove interactions, as /tg/ does by hand. /tg/ janitors mostly use the light replacer (JAN17). Spares come from cargo's "Lighting replacements" pack, which links the two MVP2 jobs |
| JAN6 | Janitorial cart: carries the bucket, mop, bag and signs; drag it around | expected | new slice | missing | SS3D-Art `janitorialcart` | `janitor.dm` `/obj/structure/mop_bucket/janitorialcart`; `code/modules/vehicles/pimpin_ride.dm` `/obj/vehicle/ridden/janicart` | /tg/ has both: the pushable cart with slots, and a rideable janicart that takes the janitor's key. Dragging reuses U7. A storage furniture item with slots |
| JAN7 | ⚑ Spills: pouring onto the floor or breaking a glass leaves a puddle | expected | new slice | missing | — | `code/modules/reagents/chemistry/holder/holder.dm` `expose` → each reagent's `expose_turf`; `code/game/turfs/open/_open.dm` `MakeSlippery` | ⚑ /tg/: no generic puddle. Splashed water wets the tile (slippery, JAN8), and only some reagents leave a cleanable decal; breaking a glass leaves shards. Decision 11 asks for puddles anyway. `PourSubstanceInteraction` only pours into containers |
| JAN8 | ⚑ Wet floor: a mopped or spilled tile stays wet for a while; running onto it slips you | expected | new slice | missing | — | `code/datums/components/wet_floor.dm` `/datum/component/wet_floor`; `code/datums/components/slippery.dm` | Decision 11, matching /tg/ (walking is safe on water, galoshes stop water slips; lube and ice slip regardless). 3D adaptation: a slip is a short Downed fall, reusing shock-and-downed. Needs `cleaning.md` |
| JAN9 | Wet floor sign: put one down to warn people | expected | new slice | missing | SS3D-Art `wetfloorsign` | `code/modules/clothing/suits/wetfloor.dm` `/obj/item/clothing/suit/caution` | In /tg/ it's only a wearable item with no effect; three are in the closet. It needs JAN8 to have a purpose |
| JAN10 | Galoshes: no slipping while worn | expected | new slice | missing | none | `code/modules/clothing/shoes/galoshes.dm` `/obj/item/clothing/shoes/galoshes` (`TRAIT_NO_SLIP_WATER`) | Needs JAN8. In /tg/ they don't help on lube or ice |
| JAN11 | Glass shards: breaking a window or bulb drops shards; pick them up or bag them | expected | new slice | partial | in game `GlassShard` | `code/game/objects/items/stacks/sheets/glass.dm` `/obj/item/shard` | The item prefab exists and is only used as a template for light fixtures. Breaks show particle shards only. /tg/ shards cut whoever steps on them barefoot (later) |
| JAN12 | Space cleaner spray: clean a tile from a distance | later | MVP3 | missing | SS3D-Art `spacecleaner` | `code/modules/reagents/reagent_containers/spray.dm` `/obj/item/reagent_containers/spray/cleaner`; `/obj/item/watertank/janitor` | /tg/ stocks the closet with a backpack water tank that sprays space cleaner. Chemistry refills it. Also cleans graffiti (no crayons in SS3D) |
| JAN13 | Holographic sign projector | later | MVP4 | missing | SS3D-Art `holographicsignprojector` | `code/game/objects/items/holosign_creator.dm` `/obj/item/holosign_creator` | In the /tg/ closet at round start |
| JAN14 | Soap: a slippery item, and scrubs a tile clean | later | MVP4 | missing | SS3D-Art `soap` | `code/game/objects/items/clown_items.dm` `/obj/item/soap` | In the /tg/ closet. Comes with the Clown's slipping kit (Decision 3) |
| JAN15 | Mousetraps against kitchen mice | later | MVP4 | missing | SS3D-Art `mousetrap` | `code/modules/assembly/mousetrap.dm` `/obj/item/assembly/mousetrap` | No mice in SS3D. /tg/ mice chew cables |
| JAN16 | Footprints: walking through blood leaves bloody footprints that also need mopping | expected | new slice | missing | none | `blood.dm` `/obj/effect/decal/cleanable/blood/footprints` | /tg/'s commonest second-hand mess, and the reason a fight in one room dirties the corridor. Rides JAN2's per-tile mess |
| JAN17 | Light replacer: replace a broken light from the hand in one click, refilled with glass or spare bulbs | expected | new slice | missing | none | `code/game/objects/items/devices/lightreplacer.dm` `/obj/item/lightreplacer` | The /tg/ janitor's main lighting tool, in the closet at round start. JAN5's by-hand swap stays for everyone else |
| JAN18 | Key ring: a head grants it one department's access for 10 minutes | later | MVP3 | missing | none | `code/game/objects/items/tools/janitorial/janitor_key.dm` `/obj/item/access_key` | (proposed) In the /tg/ janitor's bag. Needs keycard authentication (CAP14) |

### Assistant

**Core loop.** /tg/'s Assistant has no department and, on a full server, no access at all: maintenance access only applies under 20 players (`MINIMAL_ACCESS_THRESHOLD 20` in `config/game_options.txt`). They roam maintenance and scavenge tools and insulated gloves from its random loot. They help short-handed departments, ask for more access over the common channel and line up at the HoP's ID console, build things, and fight back when someone attacks them. They are also the most common traitor and the crew's spare hands in every emergency. They depend on the Captain (HoP later) for access and on cargo for gear. **Finding:** in SS3D the Assistant spawns with a toolbox and can build, drag, order cargo and roam maintenance, but there's no common radio channel to ask for anything, no maintenance loot to find, and no placed ID console to get access from. Between emergencies the job is "walk around"; the only real content arrives with S5 (traitors) and S7 (cargo).

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| AST1 | Spawn with ID (Maintenance access), headset, grey jumpsuit, toolbox | expected | — | done | in game | `code/modules/jobs/job_types/assistant/assistant.dm` `/datum/outfit/job/assistant`; `_job.dm` `/datum/outfit/job` (headset, survival box) | Same as C21. /tg/ gives no toolbox; SS3D's blue toolbox is its own addition. /tg/ access is Maintenance only, and only below 20 players (`id_trim/jobs.dm` `/datum/id_trim/job/assistant` `extra_access`), which covers SS3D's round sizes |
| AST2 | Become Assistant when no preferred job has room; late join as Assistant any time | must | — | done | — | `code/controllers/subsystem/job.dm` `overflow_role`, `set_overflow_role` | `JobResolver` fallback and the Join picker ([rounds-lobby](../architecture/systems/rounds-lobby.md)) |
| AST3 | Talk on the common radio channel | must | S4 | missing | — | `headset.dm` `/obj/item/radio/headset` (`FREQ_COMMON`) | Every /tg/ headset carries Common. The `Public` channel asset exists but isn't in compose; only Engineering and Security are. The common channel is how an Assistant asks for access, help or a doctor |
| AST4 | Roam maintenance tunnels with Maintenance access | must | — | done | in game | `id_trim/jobs.dm` `/datum/id_trim/job/assistant` (`ACCESS_MAINT_TUNNELS` in `extra_access`) | The access works; how much maintenance a map has is a map question. /tg/ drops it above 20 players unless `ASSISTANTS_HAVE_MAINT_ACCESS` is set |
| AST5 | Scavenge maintenance for tools, insulated gloves and odd gear | expected | S2 | missing | in game: `GloveInsulated`, `crowbars`, `toolboxes`, `flashlights` | `code/game/objects/effects/spawners/random/maintenance.dm` `/obj/effect/spawner/random/maintenance`; `code/modules/clothing/gloves/insulated.dm` `/obj/item/clothing/gloves/color/fyellow` | No random loot spawner exists in SS3D. This is the core Assistant activity in SS13, and the art is already in game. /tg/'s maintenance gloves are usually budget insulated gloves that sometimes fail |
| AST6 | Help out: repair and build with the toolbox | expected | — | done | in game | `code/datums/components/crafting/`; `code/game/objects/items/stacks/sheets/sheet_types.dm` (metal recipes) | `construction.md`: "Anyone can build". Same limits as C14 (no recipe browser) |
| AST7 | Order supplies at the cargo console | expected | S7 | done | in game | `orderconsole.dm` `/obj/machinery/computer/cargo/request` | ⚑ /tg/: the crew can't spend the cargo budget directly; they file a request with a reason at a request console for cargo to approve, or pay from their own account. In SS3D ordering has no access gate; orders over the threshold wait for the Captain (CAP4). Needs a cargo bay on the MVP2 map Decision 16 follows /tg/: Cargo approves, the crew requests; changes this row when the code follows `cargo.md` §3. |
| AST8 | Get extra access at the ID console | expected | S1 | partial | in game (computer mesh) | `card.dm` `/datum/computer_file/program/card_mod` | Same console as CAP8; at MVP3 the HoP takes it over (HOP1) |
| AST9 | Carry the wounded to medbay, drag crates where they're needed | expected | — | done | — | `code/game/atoms_movable.dm` `start_pulling`; `code/datums/components/riding/riding_mob.dm` (fireman carry) | Same as U7. /tg/ also has a fireman carry for people |
| AST10 | Make a makeshift spear from a rod, glass and cable | later | MVP3 | missing | in game `steelrod&makeshiftspears` | `code/datums/components/crafting/melee_weapon.dm` `/datum/crafting_recipe/spear` | Crafting is a stub awaiting redesign ([crafting](../architecture/systems/crafting.md)) |
| AST11 | Civilian bounties: pick a bounty at the bounty console, ship the item from the bounty pad for personal credits | later | MVP3 | missing | — | `code/game/machinery/civilian_bounty/bounty_machinery.dm` `/obj/machinery/computer/piratepad_control/civilian`; `code/modules/cargo/bounties/assistant.dm` | (proposed) /tg/'s structured "something to do" for assistants. Needs personal accounts and exports (CGO10) |

## MVP3 jobs

Only the `must` rows: what the job needs before it's worth adding.

### Head of Security

Leads Security: hands out lethals from the armory, directs officers over the Security channel, speaks for Security on the Command channel, and holds the second nuke pinpointer in their locker.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| HOS1 | Spawn as HoS: Security, Command and Armory access; Security and Command headset; sidearm and flash | must | MVP3 | missing | in game `StampHOS`; uniform none in the indexes | `code/modules/jobs/job_types/head_of_security.dm` `/datum/outfit/job/hos`; `closets/secure/security.dm` `/obj/structure/closet/secure_closet/hos` | /tg/: energy gun in the suit storage, HoS stun baton, cuffs, flash, HUD sunglasses; the locker adds the HoS's own laser (`/obj/item/gun/energy/e_gun/hos`, a steal target) and a nuke pinpointer. No `RoleData`. `id-access.md` §5 already lists the access set |
| HOS2 | Direct officers on Security and relay to Command | must | MVP3 | partial | — | `headset.dm` `/obj/item/radio/headset/heads/hos` | Needs radio gating (U14, SEC7) and the Command channel (CAP7) |
| HOS3 | Hold the armory and issue lethal weapons when needed | must | MVP3 | missing | in game M4; SS3D-Art shotguns, `energygun` | `id_trim/jobs.dm` `/datum/id_trim/job/head_of_security` (`ACCESS_ARMORY`); `closets/secure/security.dm` `armory1`… | Decision 7: Armory for Warden, HoS and Captain only, as in /tg/ |

### Warden

Guards the brig and armory: books prisoners in, locks their belongings in the cell's locker and dresses them in prison orange, sets their sentence on the cell timer and lets them out when it ends.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| WRD1 | Set a sentence on the cell's brig timer; the door opens when it ends | must | MVP3 | missing | none (SS3D-Art `timer` is a handheld assembly part, not a wall timer) | `code/game/machinery/doors/brigdoors.dm` `/obj/machinery/status_display/door_timer` | Needs the brig cell from SEC6. In /tg/ any officer can set it, not only the Warden |
| WRD2 | Keep the armory locked and hand out weapons | must | MVP3 | missing | in game M4; SS3D-Art shotguns | `id_trim/jobs.dm` `/datum/id_trim/job/warden` (`ACCESS_ARMORY`); `closets/secure/security.dm` `/obj/structure/closet/secure_closet/warden` | Decision 7 settles the ⚑: only Warden, HoS and Captain get Armory, as in /tg/ (officer trim has none). Lands after Playtest 1. The Warden's locker holds their compact combat shotgun, a steal target |
| WRD3 | Book a prisoner: store their belongings in a locker, give them back on release | must | MVP3 | partial | in game `SecurityLocker`, `LockerSecure` | `closets/secure/security.dm` `/obj/structure/closet/secure_closet/brig` | /tg/'s brig locker can be locked to the prisoner's ID and holds a prisoner jumpsuit and orange shoes. Taking items (U8) and lockers (U12) work; dressing the prisoner again needs U9 |
| WRD4 | Criminal records console: Wanted, Detained, Released, with a reason and crime history | must | MVP3 | missing | in game (computer mesh); SS3D-Art `consoles`, screen `consolesecurityrecords` | `code/game/machinery/computer/records/security.dm` `/obj/machinery/computer/records/security` | The Nuke Ops catalog holds criminal records back as Later; promoting it for the Warden is the owner's call. /tg/ adds citations (fines) paid at `code/game/machinery/computer/warrant.dm` |

### Chief Engineer

/tg/'s job text is "Coordinate engineering, ensure equipment doesn't get stolen, make sure the Supermatter doesn't blow up, maintain telecommunications" (`code/modules/jobs/job_types/chief_engineer.dm`). In /tg/ any engineer starts the supermatter. The CE answers for keeping it stable and holds the department's best gear (advanced magboots, blueprints, an RPD). Without an engine the CE is an engineer with more access, so the job waits on decision 13.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CE1 | Head role: Command plus all Engineering access, Command and Engineering channels | must | MVP3 | missing | in game (white hardhat in SS3D-Art `hardhats`) | `code/modules/jobs/job_types/chief_engineer.dm` `/datum/job/chief_engineer`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/chief_engineer`; `code/game/objects/structures/crates_lockers/closets/secure/engineering.dm` `/obj/structure/closet/secure_closet/engineering_chief` | No role asset; access bits and channels exist |
| CE2 | Start and keep a main engine running (the station's long-term power) | must | MVP3 | missing | SS3D-Art `emitter`, `fieldgenerator`, `particleaccelerator`, `singularityseed`, `radiationcollector`, `supermatercrystal`, `thermalelectricgenerator`; no reactor model | `code/modules/power/supermatter/supermatter.dm` `/obj/machinery/power/supermatter_crystal/engine`; `code/modules/power/singularity/emitter.dm` `/obj/machinery/power/emitter`; `code/modules/power/tesla/coil.dm` `/obj/machinery/power/energy_accumulator/tesla_coil` | ⚑ `electricity.md` §2 makes the reactor (throttle, fuel, heat) a later pass and puts singularity, supermatter and tesla out of scope. Art exists for the SS13 engines but not for SS3D's reactor. Decision 13 (supermatter) is open. /tg/: starting the engine is a Station Engineer task, not the CE's. The CE keeps it from delaminating. If the supermatter is chosen, starting it belongs in the Station Engineer section as well Decided 2026-12-01: the supermatter (Decision 13, `electricity.md` §2). |

### Atmospheric Technician

/tg/'s job text is "Ensure the air is breathable on the station, fill oxygen tanks, fight fires, purify the air" (`code/modules/jobs/job_types/atmospheric_technician.dm`). Keeps the distribution and waste loops running, refills canisters and tanks, and recovers rooms after breaches, fires and gas leaks. They spawn with a gas analyzer and keep a holofan, a firefighting backpack and an RPD in their locker. SS3D's atmos machinery is already deep enough for the routine; canisters, pipe laying and fire control are what's missing.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| ATM1 | Run the supply network: pumps, valves, filters, mixers, meters | must | — | done | in game `pipemachinery` | `code/modules/atmospherics/machinery/components/binary_devices/pump.dm` `/obj/machinery/atmospherics/components/binary/pump`; `code/modules/atmospherics/machinery/components/trinary_devices/filter.dm`, `mixer.dm`; `code/modules/atmospherics/machinery/other/meter.dm` `/obj/machinery/meter` | Atmos machinery plan; the `classic-ministation` air chamber |
| ATM2 | Set an air alarm's preset per room (filter, siphon, refill, panic) | must | — | done | in game `vent&scrubber` | `code/modules/atmospherics/machinery/air_alarm/_air_alarm.dm` `/obj/machinery/airalarm`; `air_alarm_modes.dm` `/datum/air_alarm_mode/*` | #285. /tg/ has more modes (contaminated, draught, cycle, flood, vent siphon) on top of these four |
| ATM3 | Read the gas in a room or pipe with a handheld analyzer | must | MVP3 | missing | SS3D-Art `atmosphericanalyzer` | `code/game/objects/items/devices/scanners/gas_analyzer.dm` `/obj/item/analyzer` | Decision 14: yes, at MVP3; `atmospherics.md` now specifies it as the spot check, with gauges still the main readout. /tg/ matches; it's in the tech's pocket at spawn |
| ATM4 | Portable canisters on connector ports (fill, empty, swap) | must | MVP3 | missing | SS3D-Art `canisters`, `largecanisters`, `portableairpump`, `portableairscrubber` | `code/modules/atmospherics/machinery/portable/canister.dm` `/obj/machinery/portable_atmospherics/canister`; `code/modules/atmospherics/machinery/components/unary_devices/portables_connector.dm` `/obj/machinery/atmospherics/components/unary/portables_connector` | Designed in `atmospherics.md` §6 (connector ports); no code. /tg/ matches; portable pumps and scrubbers (`portable/pump.dm`, `scrubber.dm`) use the same ports |
| ATM5 | Lay and re-route pipes | must | MVP3 | missing | in game `atmosphericpipes`; SS3D-Art `rapidpipingdevicerpd` | `code/game/objects/items/rcd/RPD.dm` `/obj/item/pipe_dispenser`; `code/game/machinery/pipe/construction.dm` `/obj/item/pipe` | Shared with ENG10 (/tg/ wrenches pipe down; it doesn't weld it) |
| ATM6 | Contain a plasma fire: firelocks seal the room, then siphon or extinguish | must | MVP3 | missing | SS3D-Art `firelock`, `fireextinguishercabinet`; in game `fire-extinguisher` | `code/game/machinery/doors/firedoor.dm` `/obj/machinery/door/firedoor` `check_atmos`; `code/game/machinery/firealarm.dm` `/obj/machinery/firealarm`; `code/game/objects/items/tools/extinguisher.dm` `/obj/item/extinguisher` | Decision 15: in scope; firelocks at MVP3 close on heat, cold or the fire alarm, as in /tg/. `atmospherics.md` now specifies firelocks and fire alarms. The 11 `FireAlarm` wall mounts on `classic-ministation` are set dressing: no code reads them. Extinguisher is U26 |
| ATM7 | Hold a breach with a holofan barrier while it's patched | expected | MVP3 | missing | none | `code/game/objects/items/holosign_creator.dm` `/obj/item/holosign_creator/atmos` | (proposed) The /tg/ Atmos Tech's breach tool, kept in their locker and the CE's. It blocks gas but lets people through, so a vented room can be refilled before the hull is fixed. Not in `atmospherics.md` |
| ATM8 | See every room's air alarm state from an atmospheric alert console | expected | MVP3 | missing | SS3D-Art `consoles` | `code/game/machinery/computer/atmos_alert.dm` `/obj/machinery/computer/atmos_alert` | (proposed) How /tg/ atmos learns about a leak or breach without walking the station. It reads the existing air alarms (ATM2). It would also make `round-config.md` §8's unannounced gas leak findable |

### Chief Medical Officer

/tg/'s job text is "Coordinate doctors and other medbay employees, ensure they know how to save lives, check for injuries on the crew monitor" (`code/modules/jobs/job_types/chief_medical_officer.dm`). The CMO's extras are a crew pinpointer in the pocket, and in the locker a hypospray, a compact defibrillator and a medical-HUD implant. So the job only adds something once the crew monitor (DOC7) and chemistry exist.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CMO1 | Head role: Command plus all Medical access, Command and Medical channels | must | MVP3 | missing | in game (`Medical.fbx` garments) | `code/modules/jobs/job_types/chief_medical_officer.dm` `/datum/job/chief_medical_officer`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/chief_medical_officer` | No role asset |
| CMO2 | Track the crew's condition from a handheld crew monitor | must | MVP3 | missing | none | `code/game/objects/items/pinpointer.dm` `/obj/item/pinpointer/crew`; `code/game/objects/items/devices/sensor_device.dm` `/obj/item/sensor_device` | Decision 9: crew monitor at MVP3. /tg/ gives the CMO a crew pinpointer, which points at crew whose sensors are on tracking. The handheld monitor (`sensor_device`) is on the paramedic's belt; the CMO's office has the console |
| CMO3 | Inject fast with the CMO's hypospray | expected | MVP3 | missing | SS3D-Art `hypospray` | `code/modules/reagents/reagent_containers/hypospray.dm` `/obj/item/reagent_containers/hypospray/cmo`; `code/game/objects/structures/crates_lockers/closets/secure/medical.dm` `/obj/structure/closet/secure_closet/chief_medical` | (proposed) The CMO's signature tool in /tg/. It needs CHM4 (medicine in the bloodstream) and art that already exists. Mentioned in CHM4's note but had no row |

### Chemist

/tg/'s job text is "Supply the doctors with chemicals, make medicine, cook up sketchy substances in the comfort of a fully reinforced room" (`code/modules/jobs/job_types/chemist.dm`). Chemists dispense base reagents, heat them to a reaction temperature while managing pH and purity, package the result at the ChemMaster, and stock medbay's medicine fridge. It needs the chemistry depth that MVP2 defers: dispensing, packaging, and medicine that acts in the bloodstream.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CHM1 | Dispense base reagents into a beaker from a chem dispenser | must | MVP3 | missing | in game `chemicaldispenser`; SS3D-Art `beakers` | `code/modules/reagents/chemistry/machinery/chem_dispenser.dm` `/obj/machinery/chem_dispenser`; `code/modules/reagents/reagent_containers/cups/_cup.dm` `/obj/item/reagent_containers/cup/beaker` | The dispenser on `classic-ministation` is set dressing. `SubstanceContainer` vessels exist |
| CHM2 | Mix and heat reagents to make a medicine | must | MVP3 | partial | SS3D-Art `chemicalheater`, `chemicalheaterv2` | `code/modules/reagents/chemistry/machinery/chem_heater.dm` `/obj/machinery/chem_heater`; `code/modules/reagents/chemistry/recipes/medicine.dm` `/datum/chemical_reaction/medicine/*` | ⚑ Substances foundation: pouring triggers fixed-ratio reactions, and containers have a temperature. There's no heater machine and no medicine recipes. /tg/: reactions also track pH and purity. Impure medicine is weaker or turns into a harmful byproduct, and buffers fix the pH. That's the skill in /tg/ chemistry and `chemistry.md` doesn't have it |
| CHM3 | Package medicine into pills, bottles and syringes | must | MVP3 | missing | SS3D-Art `chemmaster3000`, `pills`, `syringe` | `code/modules/reagents/chemistry/machinery/chem_master.dm` `/obj/machinery/chem_master`; `code/modules/reagents/reagent_containers/pill.dm` `/obj/item/reagent_containers/applicator/pill`; `code/modules/reagents/reagent_containers/syringes.dm` `/obj/item/reagent_containers/syringe` | /tg/'s ChemMaster also makes patches |
| CHM4 | Medicine acts in the patient's bloodstream (metabolism, overdose) | must | MVP3 | missing | — | `code/modules/reagents/chemistry/reagents.dm` `/datum/reagent` `metabolization_rate`, `overdose_threshold` | `chemistry.md` §8 feeds `health.md`'s systemic pools. DOC11, CMO3 and the cryo pod (decision 12) depend on it |
| CHM5 | Stock medbay's medicine fridge for the doctors | expected | MVP3 | missing | none | `code/modules/food_and_drinks/machinery/smartfridge.dm` `/obj/machinery/smartfridge/chemistry` | (proposed) The /tg/ hand-off from Chemist to Doctor: a fridge facing both rooms that anyone in medbay can take from. Without it the Chemist's output has no fixed place to go |

### Paramedic

/tg/'s job text is "Run around the station looking for patients, respond to emergencies, give patients a roller bed ride to medbay" (`code/modules/jobs/job_types/paramedic.dm`). They spawn with an emergency roller bed, a belt holding a handheld crew monitor, and a box of bandages. Their access covers maintenance and the external airlocks, and they collect a medical MODsuit from the suit storage unit for space. Dragging already works; finding the patient, a bed to roll them on, and EVA gear are missing.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| PAR1 | Locate the injured (handheld crew monitor) | must | MVP3 | missing | none | `code/game/objects/items/devices/sensor_device.dm` `/obj/item/sensor_device`; `code/game/objects/items/storage/belt.dm` `/obj/item/storage/belt/medical/paramedic` | Decision 9: crew monitor at MVP3. /tg/ matches: the monitor is on the paramedic's spawn belt, and a crew pinpointer is in their locker |
| PAR2 | Move a patient on a roller bed | must | MVP3 | partial | SS3D-Art `rollerbed` | `code/game/objects/structures/beds_chairs/bed.dm` `/obj/item/emergency_bed`, `/obj/structure/bed/medical/emergency` | Dragging (U7) covers the basic move. A roller bed needs buckling (U23) plus a draggable bed. /tg/ matches: it folds into the backpack at spawn |
| PAR3 | Bag a body and carry it | must | MVP3 | missing | SS3D-Art `bodybag` | `code/game/objects/items/tools/medical/bodybag.dm` `/obj/item/bodybag` | DOC12. In /tg/ bagging also stops the body rotting |
| PAR4 | Retrieve a body from space in an EVA suit | must | MVP3 | partial | none (crew EVA suit) | `code/game/machinery/suit_storage_unit.dm` `/obj/machinery/suit_storage_unit/medical`; `code/modules/mod/mod_types.dm` `/obj/item/mod/control/pre_equipped/medical` | Zero-g movement (U31) and magboots work; there's no crew EVA suit. Shared with ENG12 |
| PAR5 | Paramedic access: Medical plus maintenance and external airlocks; Medical channel | must | MVP3 | missing | in game `Headset` (department recolour) | `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/paramedic` | (proposed) /tg/'s paramedic trim adds maintenance tunnels and external airlocks to Medical, so they can reach a body anywhere. Without these, PAR4 stops at the first locked door. No role asset exists |

### Quartermaster

Runs cargo as a head of staff (/tg/ made the QM Command): holds the QM stamp, directs the techs (and in /tg/ the miners and bitrunners), decides how the budget is spent, and earns it back through exports and the supply shuttle.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| QM1 | Join as Quartermaster with cargo-budget approval access | must | MVP3 | missing | in game `StampQM`; none for a QM jumpsuit or cap | `code/modules/jobs/job_types/quartermaster.dm` `/datum/outfit/job/quartermaster`; `id_trim/jobs.dm` `/datum/id_trim/job/quartermaster` | ⚑ /tg/: the QM has QM, Command, Vault and cargo access and a Command headset, but no special approval right: any cargo console user approves requests (CAP4, CGO4). Set `SupplyCatalog.ApprovalAccess` to the QM's access (cargo system map extension point). Command keeps it too (cargo.md §3) Decision 16 follows /tg/: Cargo approves, the crew requests; changes this row when the code follows `cargo.md` §3. |
| QM2 | Approve or deny orders at the console | must | — | done | in game | `orderconsole.dm` `ui_act("approve")`, `ui_act("deny")` | Works today for any Command ID |
| QM3 | Earn the budget back: exports and the cargo shuttle | must | MVP3 | missing | — | `code/modules/cargo/exports.dm`; `supply.dm` `/obj/docking_port/mobile/supply` | CGO10 + CGO13. Without income, a QM only rations the stipend |

### Head of Personnel

Runs the ID console: grants and revokes access, changes jobs, and issues new IDs for late joiners and crew who lost theirs. In /tg/ the HoP is also the head of Service (Bartender, Cook, Botanist, Janitor and the rest), second in the chain of command after the Captain.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| HOP1 | Grant and revoke a crew member's access at the ID console | must | MVP3 | partial | in game (computer mesh); SS3D-Art `consoles` | `card.dm` `/datum/computer_file/program/card_mod` | Same as CAP8: the code and Change ID gate exist, no placed console |
| HOP2 | Change someone's job: new job title on the ID and the crew manifest | must | MVP3 | missing | — | `card.dm` `/datum/computer_file/program/card_mod` (apply a job trim); `code/datums/records/manifest.dm` `/datum/manifest` | The console reads `CrewRecord.JobName` but can't change it |
| HOP3 | Issue a new or replacement ID card | must | MVP3 | missing | in game `IDCard` | `closets/secure/security.dm` `/obj/structure/closet/secure_closet/hop` (`/obj/item/storage/box/ids`) | /tg/: put a blank card from the box in the console and apply a job trim. No blank card and no way to bind a card to a record from the console |
| HOP4 | Spawn as HoP: Command, Change ID and EVA access; Command headset | must | MVP3 | missing | in game `StampHOP`; uniform none in the indexes | `code/modules/jobs/job_types/head_of_personnel.dm` `/datum/outfit/job/hop`; `id_trim/jobs.dm` `/datum/id_trim/job/head_of_personnel` | /tg/ also gives every Service access and a Service + Command headset. No `RoleData`. `id-access.md` §5 already lists the access set |
| HOP5 | Lead Service: hear and direct the Service channel and speak for it on Command | expected | MVP3 | missing | — | `head_of_personnel.dm` `departments_list` (Service, Command); `headset.dm` `/obj/item/radio/headset/heads/hop` | (proposed) In /tg/ the HoP is Service's head; without it, the MVP3 Service jobs have no head to answer to |

### Science (no design yet)

SS3D has no science design. `ai-cyborgs.md` covers only robotics' end product (chassis fabrication through `crafting.md` §3's fabricator pattern), and the INDEX's `rd-material-economy` row says "none yet".

**/tg/'s loop** (`code/modules/research/`, `code/modules/experisci/`). The job text is "Do experiments, perform research, feed the slimes, make bombs" (`code/modules/jobs/job_types/scientist.dm`).

- **Points.** While any research server works, the station's techweb gains one point per second (`code/controllers/subsystem/networks/research.dm`, `TECHWEB_SINGLE_SERVER_INCOME`).
- **Research.** At the R&D console, anyone with access spends points on techweb nodes. A node costs 40 to 200 points by tier (`code/__DEFINES/research.dm`).
- **Experiments.** These are hands-on: scan the listed items, people, plants or machines with the handheld experi-scanner, test bombs at the doppler array, or do autopsies. In the current tree, 23 nodes are cheaper after an experiment and 6 need one before they can be researched.
- **Printing.** Unlocked designs print at the departmental lathes, the circuit imprinter and the exosuit fabricator. Each department has a techfab for its own designs. Material comes from the ore silo, which mining fills.
- **Around the loop.** Ordnance publishes bomb results to partners for boosts, xenobiology breeds slimes, anomaly events give cores to refine, and Robotics turns prints into cyborgs and mechs.

**A design would need to settle:**

1. How many points research earns passively, and which nodes need a hands-on experiment first. /tg/ uses passive server income plus scanning and ordnance experiments.
2. What the tech tree unlocks that other departments notice: better tools, medicine machines, weapons for Security. /tg/ delivers these through each department's own lathe.
3. A lathe that prints from real material stock. This is `crafting.md`'s fabricator, currently a stub, and it shares the materials economy with cargo. /tg/ pools materials in the ore silo.
4. How robotics hands off to `ai-cyborgs.md` (chassis fabrication) and who installs a brain.
5. Hazard and sabotage hooks, so a traitor scientist has something to misuse. /tg/ has ordnance bombs, slimes and anomalies.

### Research Director

/tg/'s job text is "Supervise research efforts, ensure Robotics is in working order, make sure the AI and its Cyborgs aren't rogue, replace them if they are" (`code/modules/jobs/job_types/research_director.dm`). Leads science, sets research priorities, and holds AI Upload access to manage the AI's laws.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| RD1 | Head role: Command plus all Research access, Command and Science channels | must | MVP3 | missing | none (no science or RD garments) | `code/modules/jobs/job_types/research_director.dm` `/datum/job/research_director`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/research_director` | A Science channel asset exists. /tg/'s trim also holds AI Upload (RD3) |
| RD2 | Choose research to unlock at the R&D console | must | MVP3 | missing | SS3D-Art `consoles`, `server` | `code/modules/research/rdconsole.dm` `/obj/machinery/computer/rdconsole`; `code/modules/research/server.dm` `/obj/machinery/rnd/server`; `code/modules/research/techweb/_techweb_node.dm` `/datum/techweb_node` | ⚑ No design (see above). /tg/: any scientist with access can research at the console. The RD leads by giving orders, not through a console permission |
| RD3 | Manage the AI's laws at the law module rack; lock down a rogue cyborg | later | MVP4 | missing | SS3D-Art `aicore` | `code/game/machinery/ai_core/law.dm` `/obj/machinery/ai_law_rack`; `code/game/objects/items/AI_modules/_AI_modules.dm` `/obj/item/ai_module` | (proposed) Half of /tg/'s RD job text. It waits on the Station AI and Cyborg (MVP4) |

### Scientist

Earns research by running experiments, then prints what was unlocked for the rest of the station. In /tg/ the points accrue from the servers, and the scientist's hands-on work is the experiments that discount or unlock nodes.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| SCI1 | Earn research points by studying an artifact or anomaly | must | MVP3 | missing | none (no artifact, anomaly or analyzer model) | `code/modules/experisci/handheld_scanner.dm` `/obj/item/experi_scanner`; `code/modules/experisci/experiment/types/scanning.dm`; `code/modules/research/ordnance/doppler_array.dm` `/obj/machinery/doppler_array`; `code/modules/research/anomaly/anomaly_refinery.dm` | ⚑ No design. /tg/: points come passively from the servers. The scientist's job is to complete experiments that unlock or discount nodes: scanning listed objects, ordnance tests, autopsies. Anomaly cores and xenobiology are side activities |
| SCI2 | Print unlocked items at a lathe from materials | must | MVP3 | missing | SS3D-Art `protolathe`, `autolathe`, `autolathe&protolathev2`, `circuitboards` | `code/modules/research/machinery/protolathe.dm` `/obj/machinery/rnd/production/protolathe`; `code/modules/research/machinery/departmental_techfab.dm`; `code/game/machinery/autolathe.dm` `/obj/machinery/autolathe`; `code/modules/mining/machine_silo.dm` `/obj/machinery/ore_silo` | `crafting.md` §3 fabricator; crafting is a stub awaiting redesign. /tg/ also has each department print its own designs at its own lathe |
| SCI3 | Science headset, channel and Research access | must | MVP3 | missing | in game `Headset` (recolour); no science garments (only the `LabCoat` in game) | `code/game/objects/items/devices/radio/headset.dm` `/obj/item/radio/headset/headset_sci`; `code/datums/id_trim/jobs.dm` `/datum/id_trim/job/scientist` | |

### Bartender

Mixes drinks from the soda and booze dispensers for the crew at the bar. Drinks have effects (alcohol makes you drunk), the bar is the crew's social hub, and the bartender keeps order with a beanbag-loaded double-barrel shotgun.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| BAR1 | Join as Bartender; a bar on the map | must | MVP3 | missing | in game `TileBar`, `DinnerBooth`, tables; SS3D-Art `barsigns` | `code/modules/jobs/job_types/bartender.dm` `/datum/outfit/job/bartender` | /tg/ kit: armor vest, reagent-scanning sunglasses, a box of beanbag shells, the drunken-brawler skillchip |
| BAR2 | Dispense drinks from a booze or soda dispenser into a glass | must | MVP3 | missing | in game `TableBoozeDispenser`, `boozedispenser` (decorative: no dispensing script); SS3D-Art `drinkingglass`, `drinkingglassset`, `wineglass` | `code/modules/reagents/chemistry/machinery/chem_dispenser.dm` `/obj/machinery/chem_dispenser/drinks`, `/obj/machinery/chem_dispenser/drinks/beer`; `code/modules/reagents/reagent_containers/cups/drinkingglass.dm` | The prefab has only tile, selection and integrity components |
| BAR3 | Mix: pour drinks together into a cocktail | must | MVP3 | partial | SS3D-Art `cocktailshaker` | `code/modules/reagents/reagent_containers/cups/drinks.dm` `/obj/item/reagent_containers/cup/glass/shaker`; `code/modules/food_and_drinks/recipes/drinks/` | `PourSubstanceInteraction` and `ReactionResolver` already do fixed-ratio reactions. Drink recipes are content; /tg/'s are reagent reactions, the same model |
| BAR4 | Drink it, and alcohol has an effect (drunk) | must | MVP3 | missing | — | `code/modules/reagents/chemistry/reagents/drinks/alcohol_reagents.dm` `/datum/reagent/consumable/ethanol`; `code/datums/status_effects/debuffs/drunk.dm` `/datum/status_effect/inebriated` | No drinking verb, no metabolism (`ReagentDefinition.MetabolismRate` exists, but the bloodstream is deferred). This is the gate's reason ("drinks with effects") |
| BAR5 | Keep order: the bar's double-barrel shotgun loaded with beanbags | expected | MVP3 | missing | SS3D-Art shotguns | `code/modules/projectiles/guns/ballistic/shotgun.dm` `/obj/item/gun/ballistic/shotgun/doublebarrel` (mapped in the bar); `code/game/objects/items/storage/boxes/security_boxes.dm` `/obj/item/storage/box/beanbag` | (proposed) An iconic /tg/ bartender tool; needs a non-lethal beanbag round |

### Cook

Cooks meals from cargo and botany ingredients and feeds a crew that gets hungry over the shift. In /tg/ the first cook is titled Chef, and the cook gets CQC inside the kitchen.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| CHF1 | Join as Chef; a kitchen on the map | must | MVP3 | missing | in game `TileKitchen`, `Microwave`, `KitchenKnife`; SS3D-Art `oven`, `stove`, `fridge` | `code/modules/jobs/job_types/cook.dm` `/datum/outfit/job/cook` | /tg/ job is Cook; the first one gets the Chef title and trim |
| CHF2 | Eat food; hunger builds over the shift and food relieves it | must | MVP3 | missing | in game `DonkPocket`; SS3D-Art `bread`, `meatpatty`, `pizza`, `cookies` and more | `code/modules/surgery/organs/internal/stomach/_stomach.dm` `handle_hunger`; `code/__DEFINES/mobs.dm` `NUTRITION_LEVEL_HUNGRY` | No eating verb or hunger. The HUD alert stack already leaves a hunger slot. Without hunger, cooking is decoration |
| CHF3 | Cook: put ingredients in the microwave or oven, get a meal from a recipe | must | MVP3 | missing | in game `Microwave` (decorative), SS3D-Art `oven`, `foodprocessor` | `code/modules/food_and_drinks/machinery/microwave.dm` `/obj/machinery/microwave`; `machinery/oven.dm` `/obj/machinery/oven`; `machinery/griddle.dm`; `code/modules/food_and_drinks/recipes/food_mixtures.dm` `/datum/crafting_recipe/food` | /tg/ assembles dishes through the crafting menu and cooks them with heat (microwave, oven, griddle). Rides the crafting/fabricator redesign or a recipe table of its own |
| CHF4 | Prepare ingredients: slice with a knife | must | MVP3 | missing | in game `KitchenKnife`; SS3D-Art `kitchenknifeset` | `code/datums/elements/food/processable.dm` `/datum/element/processable`; `code/modules/food_and_drinks/equipment/kitchen_utensils.dm` `/obj/item/knife/kitchen` | |
| CHF5 | Get ingredients: order produce with the cook's voucher at the grocery console, keep them in the kitchen fridge | expected | MVP3 | missing | SS3D-Art `fridge` | `code/game/machinery/computer/orders/order_computer/cook_order.dm` `/obj/item/cooking_voucher`; `code/modules/food_and_drinks/machinery/smartfridge.dm` `/obj/machinery/smartfridge` | (proposed) The /tg/ cook's ingredient source when Botany is empty |

### Botanist

Grows plants in hydroponics trays, keeps them watered and fed and free of pests and weeds, and supplies the Cook and Bartender with produce.

| Id | Interaction | Tier | Gate | SS3D | Art | /tg/ | Note |
|---|---|---|---|---|---|---|---|
| BOT1 | Join as Botanist; hydroponics on the map | must | MVP3 | missing | in game `JumpsuitBotany`, `TileGrass`, `TileDirt1` | `code/modules/jobs/job_types/botanist.dm` `/datum/outfit/job/botanist` | Botanist is missing from `JobRoster` (the lobby's roster list) entirely. /tg/ kit adds a plant analyzer and botanic gloves |
| BOT2 | Plant a seed in a tray | must | MVP3 | missing | SS3D-Art `hydroponicstray`, `seedpacketold`, `dirtmound` | `code/modules/hydroponics/hydroponics.dm` `/obj/machinery/hydroponics/constructable`; `code/modules/hydroponics/seeds.dm` `/obj/item/seeds` | |
| BOT3 | Tend it: water and nutrients; it grows in stages and dies if neglected | must | MVP3 | missing | SS3D-Art plant models (`wheat`, `potatos`, `cabbage`, `carrots&parsnip`, `melons`, `bananas` and more); `spade`, `cultivator` | `hydroponics.dm` `/obj/machinery/hydroponics` (water, nutrients, pests, weeds) | /tg/ adds pests and weeds as the "neglected" pressure. Water reuses substance containers |
| BOT4 | Harvest produce and hand it to the kitchen or bar | must | MVP3 | missing | SS3D-Art produce (`potatos`, `eggplant`, `watermelonv2`, `bananaold`) | `code/modules/hydroponics/grown.dm` `/obj/item/food/grown` | Feeds CHF2–CHF3 and BAR2 |
| BOT5 | Get seeds from the seed vendor and turn spare produce into nutrients at the biogenerator | expected | MVP3 | missing | none | `code/modules/vending/megaseed.dm` `/obj/machinery/vending/hydroseeds`; `code/modules/hydroponics/biogenerator.dm` `/obj/machinery/biogenerator` | (proposed) Where a /tg/ botanist's seeds and fertiliser come from; without them BOT2–BOT3 need a fixed stock |

## MVP4 jobs

One line each: what the job does and the main system it waits for.

- **Station AI:** watches the station through cameras, opens doors and runs room devices under its laws, and talks on its own channel. In /tg/ (`code/modules/mob/living/silicon/ai/ai.dm` `/mob/living/silicon/ai`) the laws are physical modules in a rack (`code/game/machinery/ai_core/law.dm` `/obj/machinery/ai_law_rack`). It speaks through holopads (`code/game/machinery/hologram.dm`), and it can click any camera-visible door, APC or machine (`code/game/machinery/camera/camera.dm`). Missing: the camera network and the remote control surface over Area devices (`ai-cyborgs.md` §2–§4), plus physical law modules. There's no architecture entry yet. Art: SS3D-Art `aicore`, `aicoreretro`, `holopad`, `securitycamera`; the AI channel asset exists.
- **Cyborg:** a player in a robot chassis that picks a model (engineering, medical, janitor, and so on) and uses its module tools from a radial. It recharges at a dock and is bound by the AI's laws. In /tg/ (`code/modules/mob/living/silicon/robot/robot_defines.dm` `/mob/living/silicon/robot`; `robot_model.dm` `/obj/item/robot_model`) Robotics builds the chassis from exosuit-fabricator parts (`code/game/objects/items/robot/robot_parts.dm` `/obj/item/robot_suit`) and installs a brain from a dead crew member or a positronic brain (`code/modules/mob/living/brain/processor/`). Cyborgs recharge at `code/game/machinery/rechargestation.dm` `/obj/machinery/recharge_station`, are repaired with a welder and cable, and are stunned by EMP. Missing: the silicon body model (EMP pool, welder and cable repair, module tools; `ai-cyborgs.md` §6) and chassis fabrication (crafting's fabricator). Art: SS3D-Art `standardcyborg`, `engineeringcyborg`, `medicalcyborg`, `janitorcyborg`, `peacekeepercyborg`, `supplycyborg`, `cyborgchargingstation`; `EngineeringBorg.prefab` is in game with only an animator (`EngineerBorgAnimatorController`), no gameplay.
- **Detective:** investigates crime scenes with the forensic scanner (fingerprints, fibers, blood) and names the culprit for Security (`code/modules/jobs/job_types/detective.dm`; `code/modules/detectivework/scanner.dm` `/obj/item/detective_scanner`). Their revolver and the scanner are in their locker. The missing system is forensics, which is on the Nuke Ops Later list. Art: SS3D-Art `detectivesrevolvers`; no forensic scanner model was found.
- **Lawyer:** advocates for prisoners, writes binding contracts and checks that Security follows Space Law (`code/modules/jobs/job_types/lawyer.dm`; badge `code/modules/clothing/under/accessories/badges.dm` `/obj/item/clothing/accessory/lawyers_badge`). /tg/ has no trial mechanic; it's roleplay around the brig and records. Missing: sentences (WRD1) and criminal records (WRD4) to work inside. Paper and stamps already work. Art: SS3D-Art `briefcases`.
- **Shaft Miner (SS14: Salvage Specialist):** takes the mining shuttle to Lavaland or the Icemoon, mines ore and fights the fauna, and feeds ore to the redemption machine for station materials and mining points (`code/modules/jobs/job_types/shaft_miner.dm`; `code/modules/mining/machine_redemption.dm`). Missing: shuttles and off-station travel, plus mining (cargo.md §8 defers it to its own design). Tools are in SS3D-Art (`pickaxe`, `miningdrill`, `oreredemptionmachine`).
- **Clown:** entertains and pranks with the bike horn (in game `BikeHorn`; /tg/ `code/game/objects/items/clown_items.dm` `/obj/item/bikehorn`), banana peels and soap (`code/modules/jobs/job_types/clown.dm`). Missing: slipping. JAN8's slip rule covers most of it.
- **Mime:** a vow of silence plus mime powers such as the invisible wall (`code/modules/jobs/job_types/mime.dm`; `code/modules/spells/spell_types/conjure/invisible_wall.dm`). Missing: a speech block on the role and a placeable invisible-wall action. The mime stamp is in game.
- **Chaplain:** holds services and funerals, cremates the dead, blesses water and protects the crew against cults with the null rod (`code/modules/jobs/job_types/chaplain/chaplain.dm`; `code/modules/library/bibles.dm` `/obj/item/book/bible`; `chaplain_nullrod.dm` `/obj/item/nullrod`). Missing: a chapel, the bible and holy water; mostly flavor until cults exist (SS3D-Art `bibles`).
- **Curator (SS14: Librarian):** writes and binds books, stocks the shelves, keeps the station's displays and reports station news (`code/modules/jobs/job_types/curator.dm`; `code/modules/library/lib_machines.dm` `/obj/machinery/bookbinder`). Missing: books as bound paper; the [paper](../architecture/systems/paper.md) system already handles writing (SS3D-Art `books`, `bookshelves`).
- **Musician (SS14 only):** plays instruments for the crew. /tg/ has no Musician job; any player can play an instrument (`code/modules/instruments/items.dm` `/obj/item/instrument`). Missing: a playable-instrument system; only the boombox and jukebox play audio (SS3D-Art `acousticguitar`, `violin`, `piano`, `electricguitars`).
- **Reporter (SS14 only):** writes news and takes photos. /tg/ has no Reporter; the Curator and anyone with a newscaster post news (`code/game/machinery/newscaster/newscaster_machine.dm`; camera `code/modules/photography/camera/camera.dm`). Missing: a newscaster network and a camera that takes photos (SS3D-Art `newscaster`, `polaroidcamera`, `newspaper`).
- **Psychologist:** talks crew through stress (Service in /tg/, Medical in SS14; `code/modules/jobs/job_types/psychologist.dm`). /tg/ gives it a mood system to work on (`code/datums/mood.dm`) and quirks such as phobias. Missing: any mood or mental-state system to treat; mostly roleplay.
- **Service Worker (SS14 only):** a generic helper behind the bar and in the kitchen. /tg/ has no such job (its nearest is the Pun Pun busser, a station-trait role). Missing: the Bartender and Cook systems (BAR, CHF) it helps with.

## What MVP2 is missing

The step 2 audit (2026-12-01) found that the systems are mostly there but several jobs have nothing to do between emergencies:

- **Idle between emergencies.**
  - **Captain:** no comms console, no all-channel headset, no evac call, no placed ID console.
  - **Assistant:** no common radio channel, no maintenance loot.
  - **Security:** nobody to arrest until S5 brings handcuffs and the Traitor.
  - **Engineer:** power has no stakes: the SMES likely outlasts a round (estimated from prefab ratings, not measured), and generators burn no fuel. Cable and pipe can't be laid, and broken APCs can't be repaired.
  - **Doctor:** nothing tells them someone is hurt: no crew monitor or medical HUD. There's no restock either: no medical vendor is placed.
  - **Cargo Technician:** the budget buys 6–8 packs a shift and nothing earns credits but the packing slips.
  - **Janitor:** almost nothing to clean, because blood and bullet holes are client-only and can't be removed, and breaks drop no shards.
- **Built but not placed.** The ID console (`IdConsoleController`), the `Public` and `Command` radio channels, a cargo bay on any station map, the solar array, a medical vendor.
- **Gaps that aren't about one job.** Anyone can send a station-wide announcement today, with no console and no access check (`CommsSubSystem.HandleAnnouncementRequest`). Hull holes delete cables and pipes for the rest of the round. Botanist is missing from `JobRoster`. No MVP2 job beyond the five built ones has a role asset.

## /tg/ re-check (2026-12-01)

Every row and the roster were re-checked against /tg/station when the owner made it the gameplay spec. Rows where /tg/ plays differently carry ⚑ and a "/tg/: …" note. Rows marked "(proposed)" in a Note are new and await the owner. Owner decisions below still stand. Open for the owner:

### Roster, Command, Security, Cargo and Service

**⚑ rows (/tg/ differs)**

- CAP4: /tg/ has no Command approval threshold; cargo approves requests itself, so the Captain's approval role is SS3D's design (cargo.md §3).
- CAP9: /tg/ Captain carries a telescopic baton, with an energy gun and a flash in the locker, not a flash in the bag and a disabler in the locker.
- CAP10: /tg/'s steal target is the Captain's spare ID (plus antique laser, medal, jetpack, disk), not the worn ID.
- CAP11: /tg/ comms console sets only green or blue; red needs two heads at keycard authentication devices.
- SEC1: /tg/ officer spawns with disabler, cuffs, flash and evidence bag, no pistol; the baton is in the locker's security belt.
- SEC11: /tg/ officers have no ballistic sidearm, so no spare magazine; lethals stay in the armory (Decision 7).
- SEC12: /tg/ shows the face name and "(as ID name)"; a stolen ID passes only with the face covered.
- CGO2: /tg/ delivers by the supply shuttle, not a pad (the pad is the first-pass stand-in, Decision 10).
- CGO4: /tg/ has no approval threshold; any supply-console user approves requests.
- CGO10: kept ⚑ marker; now settled by Decision 10 (pad until the shuttle), /tg/ exports via the shuttle.
- CGO12: /tg/ bounties are civilian and per job, shipped from a bounty pad for personal pay, not a cargo console.
- JAN7: /tg/ has no generic puddle; water wets the tile, only some reagents leave decals (Decision 11 asks for puddles anyway).
- JAN8: kept ⚑ marker; Decision 11 matches /tg/, but /tg/'s water slip is a 6 s knockdown against the owner's "briefly".
- AST7: /tg/ crew can't spend the cargo budget; they file requests at a request console or pay privately.
- QM1: /tg/ QM has no special approval right; approval is any cargo console user's.

**Proposed tier or gate changes**

- CGO11: tier later → expected, gate MVP3 → S7. /tg/ hands the scanner to every tech at spawn, and Decision 10 puts exports at MVP2. Alternatively, keep it at later if the pad shows prices.
- CAP11: gate MVP3 is consistent with /tg/ (red needs two heads); no change, noted only.
- JAN12: consider tier later → expected at MVP3, since /tg/ stocks the janitor closet with the space-cleaner water tank at round start.
- SEC9: consider moving the disabler into the spawn kit (SEC1) rather than the locker, as /tg/ does; same S5 gate.

**Proposed new rows**

- CAP13 acting captain / spare ID safe code (expected, S1); CAP14 keycard authentication (later, MVP3).
- SEC14 Security HUD glasses (expected, MVP3); SEC15 department posting (later, MVP4).
- CGO15 mail (later, MVP3); CGO16 department orders (later, MVP3); CGO17 buy privately (later, MVP3).
- JAN16 bloody footprints (expected, new slice); JAN17 light replacer (expected, new slice); JAN18 janitor key ring (later, MVP3).
- AST11 civilian bounties (later, MVP3).
- HOP5 HoP leads Service (expected, MVP3); BAR5 beanbag shotgun (expected, MVP3); CHF5 grocery voucher and fridge (expected, MVP3); BOT5 seed vendor and biogenerator (expected, MVP3).

**Roster changes**

- SS14 slot column (Reach / Packed / Relic) replaced by /tg/ `total / spawn` and a station-map landmark count (every regular job has a start landmark on all six /tg/ station maps).
- Renamed to /tg/: Chef → Cook (first cook titled Chef), Librarian → Curator, Station AI → AI, Salvage Specialist → Shaft Miner (approximate; gate MVP4 kept).
- Departments to /tg/: Head of Personnel → Service, Command; Psychologist → Service (was Medical); AI and Cyborg → Silicon (was Science); Assistant → no department (was Civilian).
- Added (proposed gates): Roboticist MVP4, Coroner MVP4, Geneticist MVP4, Prisoner MVP4; Bitrunner Skip; station-trait jobs (Bridge Assistant, Cargo Gorilla, Human AI, Pun Pun, Veteran Advisor) Skip.
- Marked SS14 only, gates kept: Musician, Reporter, Service Worker (MVP4); Visitor and the four trainee jobs (Skip).
- Virologist: removed from /tg/ and absent in SS14; no row.
- CAP1 note: /tg/'s Captain ID includes Armory; the catalog's "no Armory" is correct until Decision 7 lands after Playtest 1.
- Intro "Scope: every SS14 station job" and step 1 "every SS14 job assigned to a gate" should read /tg/ jobs once these rows are taken; the Maintenance line "Add a row only with an SS14 source" should name /tg/.

### Engineering, Medical and Science

**⚑ rows (/tg/ plays differently)**

- ENG4 ⚑: /tg/ sheds Lighting before Environment, so dark rooms keep their air. `electricity.md` §4 protects light deliberately. The owner decides whether to follow /tg/.
- DOC4 ⚑: /tg/ has no fixed defib window. Revival fails while brute or burn is 180 or more, or while the heart or brain has failed, so the Doctor heals the corpse first. SS3D's timed window is a different rule.
- DOC12 ⚑: in /tg/, corpses rot after six minutes unless bagged, refrigerated or in vacuum. That gives the morgue a job, so tier `later` may be low once anything rots.
- DOC13 ⚑: cloning is not in /tg/ (removed). Revival is the defib, revival surgery, strange reagent, or putting the brain in a cyborg. `death-cloning-respawn.md` §4–§5 has no /tg/ source.
- CE2 ⚑: in /tg/, the Station Engineers start the engine and the CE keeps it stable. If decision 13 picks the supermatter, starting it belongs in the Station Engineer section.
- CHM2 ⚑: /tg/ reactions track pH and purity, and that's where the skill is. `chemistry.md` has neither.
- RD2 ⚑: /tg/ lets any scientist with access research. The RD has no console privilege.
- SCI1 ⚑: /tg/ points are passive server income, and experiments (scanning, ordnance, autopsy) discount or unlock nodes. Proposed new interaction text: "Complete an experiment (scan the listed objects, test ordnance) to unlock or discount research".

**Owner decisions where /tg/ differs (noted, no change)**

- ENG1 and ENG14 (decision 8): /tg/'s opener is the supermatter, with PACMANs only as backup. /tg/ has no single-APC breaker event or gas-leak event; its closest are grid check and space dust.
- DOC7 (decision 9): /tg/ shows the room only at the tracking sensor level, and the wearer chooses their sensor level. The decision shows the room to everyone.

**Proposed tier or gate changes**

- DOC7: gate S3 → MVP3, to match decision 9 (crew monitor at MVP3).
- DOC12: tier later → expected, if corpse rot is ever adopted.

**Plain-error fixes to existing Notes (design docs edited 2026-12-01)**

- ENG14: the old Note said no SS3D design covers random events. `round-config.md` §8 now specifies three, and the ⚑ came off because decision 8 settled the row.
- ATM3: the old Note said `atmospherics.md` has no handheld analyzer. It does now, and decision 14 settled the row.
- ATM6: the old Note said `atmospherics.md` §12 puts firelocks out of scope. It now specifies firelocks and fire alarms, and decision 15 settled the row.
- CMO2: the item was the SS14 handheld crew monitor. /tg/'s CMO item is the crew pinpointer.
- Station AI bullet: added SS3D-Art `securitycamera` to the Art list.

**Proposed new rows**

- ENG15 T-ray scanner (expected, S7)
- ENG16 shocks and insulated gloves (expected, S7)
- DOC14 surgery (expected, MVP3)
- ATM7 holofan (expected, MVP3)
- ATM8 atmospheric alert console (expected, MVP3)
- CMO3 CMO hypospray (expected, MVP3)
- CHM5 medicine fridge (expected, MVP3)
- PAR5 paramedic access (must, MVP3)
- RD3 AI law rack (later, MVP4)

The MVP3 sections otherwise list only `must` rows, so the owner may prefer to drop the `expected` proposals from those sections until the jobs get full depth.

## Decisions for the owner

Decisions 1–4 were made by the owner on 2026-12-01. These rulings are provisional until the owner moves them into a design doc; a design doc wins where they differ. New conflicts go here as open items; agents don't settle them.

1. ~~**The MVP2 Service job.**~~ **Decided: Janitor.** Most of its art is in SS3D-Art: `mop`, `bucket`, `janitorialcart`, `soap`, `wetfloorsign`, `trashbag`, and combat and blasts already leave debris and glass to clean up. How much of the loop needs slipping is a step 2 question. Bartender waits for MVP3, when drinks have effects.
2. ~~**Head of Security at MVP2.**~~ **Decided: no.** The Captain is the only head at MVP2; with one or two officers there's nobody to lead.
3. ~~**Clown.**~~ **Decided: MVP4.** Without slipping, a Clown is just a costume.
4. ~~**Trainee jobs.**~~ **Decided: skip until player accounts exist.** Without playtime there's nothing that separates a Cadet from an Officer.

Decisions 5–15 came out of step 2. The owner agreed with the recommendations on 2026-12-01 and asked for /tg/station's gameplay over SS14's; each was re-checked against /tg/ (`tgstation/tgstation` at `44f537bd`). Where a ruling changes a design doc, the owner makes that edit.

5. ~~**Who can call evac (CAP6).**~~ **Decided: Command only.** The call and recall happen at the communications console behind Command access, so it's the Captain's call at MVP2. If too many of the crew die, the shuttle is called automatically and can't be recalled. /tg/ does both: `communications.dm` `req_access = ACCESS_COMMAND`; `SSshuttle.CheckAutoEvac` with a configurable dead-crew threshold. Changes `round-end.md` §3, which lets anyone call.
6. ~~**Restraint (SEC3).**~~ **Decided: handcuffs replace the Alt+click grab.** Dragging (U7) already does what a grab would; cuffs give a clear prisoner state (no hands, breaks free over time). Changes `inventory-storage.md` §C and `main-hud.md` §7.
7. ~~**Armory access (WRD2, HOS3, SEC11).**~~ **Decided: Warden, Head of Security and Captain only, so at MVP2 the Captain.** /tg/'s officer trim has no Armory access even on a small crew (`id_trim/jobs.dm` `security_officer`). **The change lands after Playtest 1**, because the M4 armory (C10) is for defending against Nuke Ops and an 8-player round may have no Captain. Changes `id-access.md` §5.
8. ~~**Random station events (ENG14).**~~ **Decided: fuel first, then a few events.** First the Engineer's shift opener: SMES partly charged, generators that burn fuel sheets, solars on the map (ENG1–ENG3, already in `electricity.md`). Then three /tg/ events that reuse existing systems: a grid check, space dust and a scrubber overflow (`round-config.md` §8; revised after the /tg/ re-check, since /tg/ has no single-breaker or gas-leak event).
9. ~~**Crew monitor (DOC7, CMO2, PAR1).**~~ **Decided: medical HUD at MVP2, crew monitor at MVP3.** The HUD is named in `examine.md` and is a recolour of the Security HUD. The crew monitor shows name, status and room, without coordinates, which stays inside what `pda.md` §5 defers.
10. ~~**Exports from a pad (CGO10).**~~ **Decided: yes, until the cargo shuttle exists.** The same stand-in the first pass made for delivery; a small first price table (scrap, sheets, salvaged parts). Changes `cargo.md` §6–§7 for the first pass.
11. ~~**Cleaning and slipping (JAN2, JAN8).**~~ **Decided: both, minimal.** Blood, puddles and glass shards become per-tile server state that late joiners receive, and mopping removes them. Running onto a wet tile drops you into the Downed fall briefly; walking or galoshes keep you safe, as in /tg/. Needs a new design doc (`cleaning.md`) before the Janitor's slice.
12. ~~**Cryo.**~~ **Decided: two machines.** The healing cryo pod (/tg/'s cryo cell) arrives at MVP3 with chemistry and uses the in-game `cryotube`. `cryogenics.md`'s leave-the-round machine is called **cryostorage**.
13. ~~**Main engine (CE2, MVP3).**~~ **Decided 2026-12-01: the supermatter.** Every /tg/ station map runs one. SS3D-Art has `supermatercrystal`, `emitter`, `emitterreflectors` and `teslacoil` (/tg/'s crystal powers tesla coils now; `radiationcollector` is the older setup), and its cooling loop uses atmos machinery SS3D already has. `electricity.md` §2 now specifies it in place of the reactor.
14. ~~**Handheld gas analyzer (ATM3).**~~ **Decided: yes, at MVP3.** Gauges stay the main readout; SS3D-Art has `atmosphericanalyzer`.
15. ~~**Firelocks and extinguishers (ATM6).**~~ **Decided: in scope.** The extinguisher stays after Playtest 1 (U26); firelocks at MVP3, closing on heat, cold or the fire alarm as in /tg/ (`firedoor.dm` `check_atmos`). A breached room closes them because venting to space chills it; there's no pressure trigger. Changes `atmospherics.md` §12.

Decisions 16–20 settle the /tg/ re-check's open items above, as recommended; the owner agreed on 2026-12-01. Items the re-check lists that aren't covered here stay open.

16. ~~**Cargo approval (CAP4, CGO4, QM1, AST7).**~~ **Decided: follow /tg/.** No approval threshold and no Command sign-off: whoever runs the ordering console (Cargo access) approves, and the crew file requests (`cargo.md` §3). The Captain's jobs are evac, the comms console and the ID console instead.
17. ~~**Security kit (SEC1, SEC11, C5).**~~ **Decided: the /tg/ kit for the station round, after Playtest 1.** Officers spawn with a disabler, handcuffs and a flash, with the baton on the security belt in their locker. The pistol stays for Playtest 1, which is tuned for Nuke Ops.
18. ~~**Cloning (DOC13).**~~ **Decided: dropped, as /tg/ did.** Revival is the defibrillator, then revival surgery and cyborg conversion; surgery (DOC14) is accepted at MVP3. `death-cloning-respawn.md` §5 is marked superseded.
19. ~~**New rows.**~~ **Accepted: CAP13, ENG15, ENG16, JAN16, JAN17, and CGO11 moved up to S7.** The Nuke Ops catalog takes U32 and U36. The other proposed rows stay proposals.
20. ~~**Smaller /tg/ differences (DOC4, ENG4, DOC12, CHM2, Assistant maintenance access).**~~ **Decided: keep SS3D's choices.** The timed defib window, lights kept on before air, no corpse rot, chemistry without pH, and maintenance access for Assistants stand as deliberate differences.

## Maintenance

Update a row's **SS3D** column when its work ships, as part of `update-system-docs`. Gates stay proposals until the owner assigns them. Add a row only with a /tg/ source or an owner decision.
