> Purpose: the jobs a station round should have and, per job, the player interactions that make it worth playing, from /tg/station as the default gameplay spec and SS14 as the source for item lists, crossed against what SS3D has and what art exists
> Status: draft — job roster and decisions 1–12, 14, 15 decided by the owner 2026-12-01; decision 13 and the row gates await the owner
> Owner sign-off: —
> Scope: every SS14 station job; full depth only for the jobs gated to MVP2
> Sources: /tg/station `tgstation/tgstation` at `44f537bd` (2026-12-01) for decisions 5–15; rows were sourced from SS14 before the owner made /tg/ the gameplay spec, and a /tg/ re-check of the rows is open. SS14 `space-wizards/space-station-14` local checkout at `f5d967135b`: `Resources/Prototypes` (`P/`), `Resources/ServerInfo/Guidebook` (`G/`), `Resources/Locale/en-US` (`L/`); map job slots in `P/Maps/*.yml`. SS3D audit of `57eb3dca7` (2026-12-01).

# Expected content: station round

The sibling of [expected-content.md](expected-content.md), which covers the Nuke Ops round. That catalog lists interactions; this one first decides **which jobs exist at which gate**, then lists what each job needs to do. Tiers and columns match the Nuke Ops catalog: `must` is the minimum for the job to be worth playing, `expected` is what players notice missing in their first rounds, `later` comes after.

The work runs in four steps:

1. **Job roster** (decided 2026-12-01): every SS14 job assigned to a gate.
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

SS14 slot counts come from three of its smallest maps: **Reach** (0–7 players), **Packed** (7–35) and **Relic** (15–35). `∞` means unlimited, `·` means the map has no slot. Reach is the best guide to what SS14 considers the minimum crew.

### MVP2 — seven jobs

| Job | Department | SS3D | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|---|
| Captain | Command | done | 1 / 1 / 1 | Holds the disk, approves cargo orders over the threshold (Command access), the only head of staff at this gate |
| Security Officer | Security | done | 1 / 3 / 1 | Stops the traitor: stun, cuff, brig (MVP2 S5) |
| Station Engineer | Engineering | done | 1 / 4 / 2 | Keeps power, air and the hull working (MVP2 S2) |
| Medical Doctor | Medical | done | 1 / 3 / 2 | Treats and revives (MVP2 S3) |
| Cargo Technician | Cargo | missing | 1 / 2 / · | Runs the ordering console and the cargo pad from cargo's first pass (MVP2 S7) |
| Janitor | Service | missing | 1 / 1 / · | The one Service job: a job that isn't about combat or emergencies (Decision 1) |
| Assistant | Civilian | done | ∞ / ∞ / ∞ | The default job and the fallback when preferences don't fit |

### MVP3 — departments with depth

| Job | Department | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|
| Head of Security | Security, Command | 1 / 1 / 1 | Leads security; needs more than one officer to lead |
| Warden | Security | · / 1 / 1 | Runs the brig and armory; needs brig timers and prisoner processing |
| Chief Engineer | Engineering, Command | · / 1 / 1 | Head of engineering; needs a department big enough to lead |
| Atmospheric Technician | Engineering | 1 / 2 / 2 | SS3D's atmos machinery is already deep enough to make this a real job |
| Chief Medical Officer | Medical, Command | · / 1 / 1 | Head of medical |
| Chemist | Medical | 1 / 2 / 1 | Needs chemistry depth (MVP3 per the hub) |
| Paramedic | Medical | · / 1 / 1 | Retrieves bodies; cheap once dragging and medical work |
| Quartermaster | Cargo, Command | · / 1 / · | Needs the cargo economy (exports, shuttle) to be worth a head |
| Head of Personnel | Command | · / 1 / 1 | Changes IDs at the ID console (`id-access.md`); needs late join and job changes |
| Research Director | Science, Command | · / 1 / 1 | Science has no design yet beyond robotics (`ai-cyborgs.md`) |
| Scientist | Science | 1 / 4 / 1 | Same: the whole department waits for a science design |
| Bartender | Service | 1 / 1 / · | Needs drinks with effects (substances metabolism) |
| Chef | Service | 1 / 1 / · | Needs food and cooking |
| Botanist | Service | 1 / 1 / · | Needs plant growing; feeds the Chef and Bartender |

### MVP4 — the full ensemble

| Job | Department | SS14 (Reach / Packed / Relic) | Why this gate |
|---|---|---|---|
| Station AI | Science | · / 1 / 1 | `ai-cyborgs.md`; the hub puts AI and cyborgs at MVP4 |
| Cyborg | Science | · / 2 / · | Same |
| Detective | Security | · / 1 / 1 | Needs forensics, which is on the held-back list |
| Salvage Specialist | Cargo | 1 / 2 / · | Needs off-station travel (shuttles) |
| Clown | Service | 1 / 1 / · | Iconic and on SS14's smallest map; needs slipping (Decision 3) |
| Mime | Service | 1 / 1 / · | Mostly a roleplay rule (no speech) |
| Chaplain | Service | · / 1 / 1 | Flavor job |
| Lawyer | Service | · / 1 / 1 | Needs a legal process to work inside |
| Librarian | Service | · / 1 / · | Needs books and writing |
| Musician | Service | 1 / 1 / · | Needs instruments |
| Reporter | Service | · / · / · | Not on any small map |
| Psychologist | Medical | · / · / · | Not on any small map |
| Service Worker | Service | · / 2 / · | A generic helper for Bar and Kitchen; only useful once those exist |

### Skip

| Job | Reason |
|---|---|
| Security Cadet, Medical Intern, Technical Assistant, Research Assistant | SS14's trainee versions of a job, gated by playtime. Without player accounts (`player-accounts.md`) there is no playtime to gate on. Revisit with accounts (Decision 4) |
| Visitor | Not a crew job; joins with no access |
| Central Command, ERT, CBURN, Death Squad | Spawned by admins, not picked in the lobby; belong to admin tools |
| Fun roles (cluwne, wizard gear, and so on) | Admin events |

## MVP2 jobs

Each job opens with its **core loop**: what fills a 20-minute shift, who the job depends on and who depends on it. **Every Gate in these tables is an agent proposal (2026-12-01); the owner assigns gates.** `S1`–`S7` are [MVP2](mvp2-station-round.md) slices; "new slice" means the Janitor needs one. `MVP1 (Cn)` means the row is already gated in the Nuke Ops catalog. Rows marked ⚑ are open under [Decisions for the owner](#decisions-for-the-owner).

### Captain

**Core loop.** In SS14 the Captain's shift is coordination: they hear every department on the master-key headset, make station announcements and set the alert level at the communications console, approve big cargo orders, hand out access, keep the disk and the other things traitors are sent to steal, and decide when to call the evacuation shuttle. Every department depends on them for authority (access, orders, evac); they depend on Security to protect them and the disk. **Finding:** in SS3D today the Captain can approve cargo orders and guard the disk, and that's all. There's no comms console, no all-channel headset, no evac call, and no placed ID console, so between emergencies the Captain has almost nothing to do.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CAP1 | Spawn as Captain: Command-access ID, headset, captain's uniform and cap, pinpointer | must | — | done | in game | `P/Roles/Jobs/Command/captain.yml` `CaptainGear` | Access is enumerated per `id-access.md` §5 (every department plus Bridge, Captain's Office, Change ID, EVA; no Armory). The Captain and Assistant share the generic `PDA` and `IDCard` assets, a stand-in until job cards exist |
| CAP2 | Hold or hide the nuclear disk | must | — | done | in game | `P/Catalog/Fills/Lockers/heads.yml` `LockerFillCaptainNoLaser` `NukeDisk` | Same as C1. In a station round the disk is also a traitor steal target (CAP10) |
| CAP3 | Find the disk again with the pinpointer | expected | — | done | in game | `heads.yml` `PinpointerNuclear` | Same as C2 (M14) |
| CAP4 | Approve or deny cargo orders over the threshold at the ordering console | expected | — | done | in game | `G/Cargo/Cargo.xml`; `P/Entities/Structures/Machines/Computers/computers.yml` `ComputerCargoOrders` | `CargoConsoleController.HasApprovalAccess` checks the catalog's approval access (Command). At MVP2 the Captain is the only Command ID, so every big order waits on them. Needs a map with a cargo bay (S7) |
| CAP5 | Make a station announcement from the communications console | expected | S4 | partial | in game (`ClassicComputers` mesh, as the cargo console); SS3D-Art `consoles`, screen `consolecmd` | `computers.yml` `ComputerComms` (`AccessReader: Command`) | Same as C4. Anyone can type `/announce` today (`StationAlerts` isn't CodeOnly); there's no console and no Command gate |
| CAP6 | Call, and recall, the evacuation shuttle | must | S6 | missing | in game (computer mesh); SS3D-Art `consoles` | `computers.yml` `ComputerComms` `CommunicationsConsole` | ⚑ `round-end.md` §3 lets **any crew member** call evac from a call console with no access gate (§12 lists the policy as open). In SS14 the call is on the comms console behind Command access, which makes evac the Captain's call. The owner decides who can call |
| CAP7 | Hear and talk on every department channel (master-key headset) | expected | S4 | missing | — | `P/Entities/Clothing/Ears/headsets_alt.yml` `ClothingHeadsetAltCommand` (`EncryptionKeyStationMaster`); `G/Command.xml` | The `Command` channel asset exists but isn't in compose; only Engineering and Security are, and to everyone. Without it, the Captain can't coordinate departments, which is their actual job at MVP2 |
| CAP8 | Grant or revoke a crew member's access at the ID console | expected | S1 | partial | in game (computer mesh); SS3D-Art `consoles` | `computers.yml` `ComputerId`; `G/Command.xml` | `IdConsoleController` grants and revokes levels behind Change ID and logs it (`id-access.md` §7), but no prefab or scene places it ("debug ID console"). At MVP2 the Captain is the only Change ID holder, so this is how an Assistant gets more access (AST8). The cheap part: the code exists |
| CAP9 | Carry a self-defence weapon: flash in the bag, disabler in the locker | expected | S5 | missing | SS3D-Art `flash`, `disabler`, `captainslasergun` | `captain.yml` `CaptainGear` `Flash`; `heads.yml` `WeaponDisabler`, `LockerFillCaptainLaser` `WeaponAntiqueLaser` | `gamemodes-roles-traits.md`: "the Captain has no weapon". The flash comes with SEC8. The antique laser is on the Nuke Ops Later list |
| CAP10 | Be a target: the Captain's ID, gun and disk are traitor steal objectives | expected | S5 | missing | — | `P/Objectives/traitor.yml` `CaptainIDStealObjective`, `CaptainGunStealObjective`, `NukeDiskStealObjective` | `objectives.md` §4 already names "a head's ID" as a steal target. This gives the Captain a reason to guard their office during a traitor round |
| CAP11 | Set the station alert level (green / blue / red) | later | MVP3 | partial | — | `computers.yml` `ComputerComms`; `P/AlertLevels/` | Same as U27: an announcement only, no alert state or lighting |
| CAP12 | Door remote, spare ID safe, medals, captain's stamp | later | MVP3 | partial | in game `StampCaptain`; SS3D-Art `captainsmedals`, `displaycase` | `heads.yml` `DoorRemoteCustom`, `MedalCase`, `RubberStampCaptain` | Stamps already work on paper and on cargo slips ([paper](../architecture/systems/paper.md)). The door remote is on the Nuke Ops Later list |

### Security Officer

**Core loop.** An SS14 officer patrols, answers radio calls about crimes, and runs the arrest chain: stun (baton, flash, disabler), cuff, search and take contraband, walk the prisoner to the brig, lock them in, and let them go when their time is up. They depend on the crew to report crimes over the radio and on Medical to patch up whoever got hurt in the arrest; the crew depend on them to stop the traitor. **Finding:** without a Traitor (S5) and handcuffs, a station-round officer has no arrest to make and nothing to do between emergencies; today the job is a Nuke Ops defender only. The arrest chain is the whole of S5 for this job.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| SEC1 | Spawn geared: pistol, stun baton, armor vest, helmet, security glasses, security headset and ID | must | — | done | in game | `P/Roles/Jobs/Security/security_officer.yml` `SecurityOfficerGear`; `P/Catalog/Fills/Lockers/security.yml` `FillLockerSecurity` | SS3D also gives brute and burn patches. Missing against SS14: flash (SEC8), handcuffs (SEC3), a spare magazine (SEC11) |
| SEC2 | Knock a suspect down with the stun baton | must | MVP1 (C8) | partial | in game | `P/Entities/Objects/Weapons/security.yml` `Stunbaton` | Same as C8, awaits the owner's hand test |
| SEC3 | Handcuff a downed or stunned suspect | must | S5 | missing | SS3D-Art `handcuffs`, `cablerestraints` | `P/Entities/Objects/Misc/handcuffs.yml` `Handcuffs` | Same as C7 and U9. ⚑ `inventory-storage.md` §C and `main-hud.md` §7 restrain a suspect with an **Alt+click grab escalation**, which has no code. SS14 restrains only with cuffs. The owner decides whether cuffs replace the grab restraint or sit beside it. The Restrained alert sprite already exists (`MainHudSubSystem`) |
| SEC4 | Lead or drag a cuffed prisoner; they can't use their hands and can struggle free over time | must | S5 | partial | — | `handcuffs.yml` `breakoutTime: 3`; `G/Security/Security.xml` | Dragging is done (U7). The cuffed state (no hands, breakout, uncuff, harm-mode shove on uncuff) comes with SEC3 |
| SEC5 | Search a suspect and take contraband | must | — | done | — | `P/Body/species_base.yml` `Stripping` | Same as U8. `inventory-storage.md` §C: taking from a restrained character is quick |
| SEC6 | Lock a prisoner in a brig cell | must | S5 | partial | in game (airlocks); SS3D-Art `windoor` | `G/Security/Security.xml`; `P/Entities/Structures/Doors/` | Doors already keep to their room's access, so a cell door with Security access holds anyone without it. Needs a mapped brig on the MVP2 station; I didn't verify that one exists |
| SEC7 | Talk on the Security radio channel, closed to non-Security headsets | must | S4 | partial | — | `P/Entities/Clothing/Ears/headsets.yml` `ClothingHeadsetSecurity` | Same as U14. Today anyone can pick Security in Tab compose. Crime reports reach officers here |
| SEC8 | Blind or stun with a flash | expected | S5 | missing | SS3D-Art `flash` | `security.yml` `Flash`; `G/Security/Security.xml` (Flashes) | Same as C9. Also the Captain's weapon (CAP9). Security glasses protect from it in SS14 |
| SEC9 | Ranged non-lethal: disabler, or the taser | expected | S5 | partial | in game `taser`; SS3D-Art `disabler` | `P/Entities/Objects/Weapons/Guns/Battery/battery_guns.yml` `WeaponDisabler` | The taser exists ([combat](../architecture/systems/combat.md)) but was taken out of the kit for the stun baton. SS14 puts a disabler in every security locker |
| SEC10 | Security belt holding the baton and two pairs of cuffs | expected | S5 | missing | none (only the engineering `Toolbelt` is in game) | `P/Catalog/Fills/Items/belt.yml` `BeltSecurityEntityTable` | The belt is where officers keep the arrest kit; without one the baton rides in the backpack |
| SEC11 | Spare magazine; armory with lethal guns | expected | MVP1 (C6, C10) | missing | in game M4; SS3D-Art shotguns, `lasercarbine` | `security_officer.yml` `MagazinePistol`; `security.yml` `GunSafe*` | Same as C6 and C10 (M1c). ⚑ see WRD2: in SS3D officers carry Armory access |
| SEC12 | Identify a suspect: examine reads the name on their ID | expected | — | done | — | `P/Entities/Mobs/base.yml` `Examiner` | `examine.md` §5: "Identity if presenting an ID". A stolen ID fools it, as intended |
| SEC13 | Mark someone wanted; Security HUD shows it | later | MVP3 | missing | in game security glasses (no HUD) | `computers.yml` `ComputerCriminalRecords`; `G/Security/CriminalRecords.xml` | See WRD4. Criminal records are on the Nuke Ops Later list |

### Station Engineer

**Core loop.** In SS14 the shift opens with the station running on batteries. Engineers have 5–10 minutes to start generators (AME, then solars, then a singularity or tesla engine), then spend the rest of the shift on repairs: random events (meteors, breaker flips, gas leaks, grid checks), sabotage and combat damage. In SS3D today an engineer can seal breaches, rebuild walls and floors, refill rooms through air alarms, swap bulbs and toggle APC breakers. All of that responds to damage someone else caused. Power asks nothing of them. `classic-ministation` starts its three PACMAN generators **off** and its two SMES **charged** (100 kWh each). At prefab ratings (about 0.2–0.5 kW per vent, airlock or vendor), the SMES alone should carry the station for hours, so the generators never matter. This is an estimate from prefab values, not a measured run. Once switched on, a generator burns no fuel. Cable can't be laid or cut in a round, so a blast that takes out a hull tile also deletes its cables and pipes for good. **Finding: in a round with no traitor action, the engineer has nothing to do.** Everyone depends on engineers for power and air. Engineers depend on cargo for materials (S7) and on medical when they get hurt in vacuum.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| ENG1 | Bring power online at round start: switch on the generators before the SMES drains | must | S2 | partial | in game `pacmangenerator`, `smes` | `G/Engineering/Power.xml` ("Starting Out"); `P/Entities/Structures/Power/Generation/portable_generator.yml` `PortableGeneratorPacman` | The PACMAN toggles on and off (`FuelPowerGenerator`, 10 kW), and the SMES has a machine panel. What's missing is the stake: the map starts the generators off, but the 200 kWh of charged SMES outlasts a shift. To make this the shift opener, start the SMES partly charged or give the station a real load |
| ENG2 | Fuel a generator (load sheets; it runs dry) | expected | S7 | missing | none (no plasma or uranium sheet model; a recolour of `steelsheet` would do) | `G/Engineering/PortableGenerator.xml`; `portable_generator.yml` `PortableGeneratorPacman` | `electricity.md` §2 already specifies "load it with fuel sheets … until the fuel runs out". The code has a `LowFuel` blend shape but no fuel. Fuel is what makes this a recurring task and gives cargo something to deliver |
| ENG3 | Set up and aim a solar array (tracker or by hand) | expected | S2 | partial | in game `solarpanel`, `solartrackingbeacon` | `G/Engineering/SolarPanels.xml`; `P/Entities/Structures/Power/Generation/solar.yml` `SolarPanel` | `SolarPanel`, `SolarTrackingBeacon` and `SolarCycle` all ship, but `classic-ministation` has no solar array. This is map content, not code |
| ENG4 | Check SMES and APC charge; flip an APC's channel breakers | must | — | done | in game `apc`, `smes` | `G/Engineering/PowerStorage.xml`; `P/Entities/Structures/Power/apc.yml` `APCBasic`; `P/Entities/Structures/Power/smes.yml` `SMESBasic` | Machine panels for the APC (breakers, cell) and the SMES. Load shedding goes Equipment, then Environment, then Lighting |
| ENG5 | Lay cable with a coil; cut it with wirecutters | must | S7 | missing | in game `cables`, ElectricalCable item | `P/Entities/Objects/Tools/cable_coils.yml` `CableApcStack`, `CableHVStack`; `G/Engineering/Power.xml` | `electricity.md` §3 and §6 make cable a real object you lay and cut, and the Engineer's role text says "lays cable", but the coil in their belt has no interaction. Hull holes delete underfloor cable (`structural-destruction-floors`), so after any blast the cut-off side stays off the grid for the rest of the round. This is also the cut-cable sabotage `electricity.md` example B depends on |
| ENG6 | Repair or replace a broken APC | expected | S7 | missing | in game `apc` | `P/Entities/Structures/Power/apc.yml` `APCBasic`; `P/Catalog/Fills/Lockers/engineer.yml` `APCElectronics` | A broken APC (`BreakableDevice`) leaves its room dark for the round; `explosives-destruction.md` §9 calls repair "a later pass". Gunfire and C4 make this common in MVP1 rounds already |
| ENG7 | Seal a hull breach and refill the room | must | — | done | in game | `G/Engineering/ExpandingRepairingStation.xml`, `G/Engineering/Spacing.xml` | Same as C11 and C12 |
| ENG8 | Rebuild walls, windows and floors from sheets and tiles | must | — | done | in game `steelsheet`, `glasssheet` | `G/Engineering/Construction.xml` | Construction MVP1. The recipe browser is C14 (partial) |
| ENG9 | Replace broken light bulbs | expected | — | done | in game `lights` | `P/Entities/Objects/Tools/light_replacer.yml` `LightReplacer` | Spares in the YouTool vendor. SS14's light replacer is `later` |
| ENG10 | Re-lay a cut gas pipe | expected | S7 | missing | in game `atmosphericpipes` | `G/Engineering/Pipes.xml`; `P/Entities/Structures/Piping/Atmospherics/pipes.yml` `GasPipeStraight` | Same failure as ENG5 for air: a hull hole deletes the supply line and the rooms past it can't be refilled. `atmospherics.md` §8 describes the repair (cut the segment out, weld a new one in). Shared with ATM5 |
| ENG11 | Engineering headset and channel; Engineering access | must | S4 | partial | in game `Headset` (department recolour) | `P/Roles/Jobs/Engineering/station_engineer.yml` `ClothingHeadsetEngineering` | Access is done. An Engineering channel asset exists, but the Engineer spawns with the generic `Headset` and headset gating is data only (U14) |
| ENG12 | Magboots and an EVA suit for outside hull work | expected | S2 | missing | magboots: in game (`SyndicateMagboots` to recolour); suit: none | `P/Catalog/Fills/Lockers/engineer.yml` `FillEngineerHardsuit`; `P/Entities/Clothing/Shoes/magboots.yml` `ClothingShoesBootsMag` | The EVA gear plan promised "Engineers get recoloured magboots when M0 adds the role". The role exists, but its loadout has no magboots. Crew EVA suits are waiting for art |
| ENG13 | See which rooms lack power from a console | expected | MVP3 | missing | SS3D-Art `consoles` | `P/Entities/Structures/Machines/Computers/computers.yml` `ComputerPowerMonitoring`; `G/Engineering/InspectingPower.xml` | The Map Editor's Power view (`PowerProblemAnalyzer`) already computes this, but only admins can see it. An in-round console could reuse it. `electricity.md` §6 defers a network panel to `hacking-interface.md` |
| ENG14 | Station events that make work during a quiet shift (meteor swarm, breaker flip, gas leak, grid check) | expected | S2 | missing | — | `P/GameRules/events.yml` `BreakerFlip`, `GasLeak`, `PowerGridCheck`, `VentClog`; `P/GameRules/meteorswarms.yml` | ⚑ No SS3D design covers random station events (`round-config.md` doesn't mention them). SS14 relies on these to keep Engineering busy. Without them, or without ENG1/ENG2 as an ongoing task, the job has no loop between attacks. Needs an owner decision on whether MVP2 has them |

### Medical Doctor

**Core loop.** A Doctor in SS14 spends a quiet shift watching the crew monitor for injured crew, treating walk-ins, stocking and fetching chemicals with the Chemist, retrieving bodies and cloning the dead. In SS3D the treatment itself is deep: a live health scan; patches, gauze and dressings; splints, transfusion, antitoxin, oxygen and CPR from the medkit; a defibrillator; and dragging a patient back to medbay. All of it needs an emergency to start. Nothing tells the Doctor someone is hurt except radio and chance. With no rot, no corpse can be lost by waiting, and medbay's cryotube and chem dispenser on `classic-ministation` are set dressing. **Finding: between fights the Doctor waits for a radio call.** The cheapest fix is a way to find the hurt: a crew monitor, or a medical HUD. Everyone depends on the Doctor after combat, breaches and blasts. The Doctor depends on dragging (U7), on Security to stop the attacker, and on Engineering for medbay's power and air.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| DOC1 | Scan a patient with a health analyzer | must | — | done | in game `healthscanner` | `P/Entities/Objects/Specific/Medical/healthanalyzer.yml` `HandheldHealthAnalyzer` | Same as C16 |
| DOC2 | Treat brute and burn; stop bleeding | must | — | done | in game `medicalpatches`, `gauze`, `medkits` | `P/Entities/Objects/Specific/Medical/healing.yml` `Brutepack`, `Ointment`, `Gauze` | Same as C17 and C18 |
| DOC3 | Systemic treatment: splint, blood transfusion, antitoxin, oxygen, CPR | expected | — | done | in game `medkits` | `healing.yml` `Bloodpack`; `G/Medical/MedicalDoctor.xml` | Health Phase 5; all of these come from the medkit. There's no separate blood-bag item yet; SS14 restocks with `Bloodpack` |
| DOC4 | Defibrillate inside the window | must | — | done | in game `portabledefibrillator` | `P/Entities/Objects/Specific/Medical/defib.yml` | Same as C19. `death-cloning-respawn.md` §3 gives the defib a battery and a wall dock; the code has neither. Not needed for MVP2 |
| DOC5 | Drag a patient or body back to medbay | must | — | done | — | `P/Body/species_base.yml` `Puller` | Same as U7 |
| DOC6 | Lay a patient on a medical bed to work on them | expected | S3 | partial | in game beds, `sleeperbed`; SS3D-Art `rollerbed` | `P/Entities/Structures/Furniture/beds.yml` `MedicalBed`; `P/Entities/Structures/Furniture/rollerbeds.yml` `RollerBed` | Same blocker as U23: `SitInteraction` exists, but no prefab has a `SeatAnchor`. A downed patient keeps crawling away |
| DOC7 | Find the injured: crew monitor console reading suit sensors | expected | S3 | missing | SS3D-Art `consoles` (+ `consolecrewmonitor` screen video) | `P/Entities/Structures/Machines/Computers/computers.yml` `ComputerCrewMonitoring`; `P/Entities/Clothing/Uniforms/base_clothinguniforms.yml` `SuitSensor` | ⚑ `pda.md` §5 deliberately defers live crew location until a tracking or sensor system is designed. This is the main SS14 answer to the quiet shift. A version without coordinates (name plus alive, hurt, critical or dead, with the room name) might fit `pda.md`'s line. Owner call |
| DOC8 | Medical HUD: see who is hurt at a glance | expected | S3 | missing | none (the Security HUD is in game and could be recoloured) | `P/Entities/Clothing/Eyes/hud.yml` `ClothingEyesHudMedical` | `examine.md` names a medical HUD (healthy, injured, critical, dead) as the first gear to add examine lines. Cheap, and sends the Doctor out walking the halls |
| DOC9 | Medbay access, Medical headset and channel | must | S4 | partial | in game `Headset` (department recolour) | `P/Roles/Jobs/Medical/medical_doctor.yml` `ClothingHeadsetMedical` | As ENG11: the channel exists, but the Doctor wears the generic `Headset` and gating is U14. "Medic!" on the Medical channel is the Doctor's main way in to the action |
| DOC10 | Restock supplies from a medical vendor | expected | S3 | missing | in game `vendingmachines` (`NanoMed`, `NanoMedPlus` meshes) | `P/Entities/Structures/Machines/vending_machines.yml` `VendingMachineMedical` | The Doctor spawns with one medkit and three patches, and lockers keep no contents in station templates, so medbay runs out after the first fight. A NanoMed reuses the vending panel |
| DOC11 | Emergency medipen; painkiller and stimulant | expected | MVP3 | missing | SS3D-Art `hypospray`, `syringe`, `pills`; no medipen model | `P/Entities/Objects/Specific/Medical/hypospray.yml` `EmergencyMedipen`, `Hypospray` | Same as C20. `health.md` §6 designs painkillers and stimulants, but injected medicine needs the bloodstream (CHM4) |
| DOC12 | Bag a corpse; store it in the morgue | later | MVP3 | missing | SS3D-Art `bodybag`, `morguetray` | `P/Entities/Objects/Specific/Medical/morgue.yml` `BodyBag`; `P/Entities/Structures/Storage/morgue.yml` `Morgue` | SS3D bodies don't rot, so a morgue is only storage. It matters once cloning exists or a paramedic carries bodies |
| DOC13 | Clone a dead crew member | later | MVP3 | missing | none (no cloning pod model; SS3D-Art has only the `consolecloning` screen video) | `P/Entities/Structures/Machines/cloning_machine.yml` `CloningPod`; `G/Medical/Cloning.xml` | MVP2 keeps cloning thin or deferred (the dotted edge). `death-cloning-respawn.md` §4–§5 specifies DNA records, biomass and the fabricator job pattern. Respawn is off by default, so in MVP2 the defib is the only way back |

Not rows: SS14's cryo pod heals, but ⚑ `cryogenics.md` uses "cryo" for a voluntary leave-the-round pod. The `cryotube` in game would need a different name and design to work as a healing machine. Surgery (`surgery.md`) is held back per the Later list.

### Cargo Technician

**Core loop.** The tech watches the Supply channel and the console for requests, orders packs and waits the minute until each crate lands on the cargo pad. Then they check the packing slip against the contents, drag the crate to the department that asked, get the recipient to sign, stamp the slip and hand it in at the console for credits. Every department depends on cargo for spare parts, oxygen, armor and medicine. Cargo depends on Command to approve anything over 500 credits and on the crew to tell it what they need. **Finding: the loop runs dry within the first ten minutes.** The budget is 3000 credits plus a 150 stipend every 5 minutes, about 3600 over a 20-minute shift. That's 6–8 packs. Once it's spent, or nobody asks for anything, the tech has nothing to do. SS14 fills the gap with selling (exports), bounties and salvage. **MVP2 needs one source of income the tech can earn**, and the smallest is an export pad (CGO10). Bounties wait for MVP3 and salvage for MVP4.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CGO1 | Join as Cargo Technician: Cargo + Maintenance access, cargo jumpsuit, headset, spawn in the cargo bay | must | S7 | missing | in game `Headset`, lobby icon `CargoTechnician.png`; none for a cargo jumpsuit (a texture recolor of the in-game jumpsuit mesh) | `P/Roles/Jobs/Cargo/cargo_technician.yml` `CargoTechGear` | `JobRoster` lists the job with no role asset (`Assets/Content/Data/Roles/` has none). `AccessLevel.Cargo` and the `cargo` area default exist. SS14 adds an appraisal tool to the kit (CGO11) |
| CGO2 | A cargo bay on a station map: console, pad, a stamp set and spare crates | must | S7 | missing | in game (`CargoOrderingConsole`, `CargoPad`, `SupplyCrate`, `StampAccepted`/`StampDenied`) | `P/Entities/Structures/cargo_telepad.yml` `CargoTelepad` | Cargo-first-pass status: "no station map has a cargo bay". All the parts are in the map editor catalog. SS14's small maps use a telepad, the same idea as SS3D's pad |
| CGO3 | Order a pack at the console against the shared budget | must | — | done | in game | `P/Entities/Structures/Machines/Computers/computers.yml` `ComputerCargoOrders` | 12 packs, 3000 start, 150 per 300 s stipend, 60 s delivery (`SupplyCatalog.asset`). Ordering isn't access-gated |
| CGO4 | Orders over the threshold wait for approval at the console | must | — | done | — | `G/Cargo/Cargo.xml` (Ordering) | Approval takes Command access until a Quartermaster exists (QM1). A pending order is announced on the Supply channel |
| CGO5 | Order on someone's behalf: recipient (and reason) on the order and the crate label | expected | S7 | missing | — | `G/Cargo/Cargo.xml` ("provide the recipient, type an appropriate reason") | The label and the slip name the **orderer**. When the tech orders for Medical, the crate reads "ordered by" the tech, and the signing bonus only pays if the tech signs. Today the requester has to walk to the console and order it themselves. A "for" field fixes delivery and the signing bonus |
| CGO6 | Receive the crate: lid by hand, wooden crate with a crowbar, secure crate with an ID | must | — | done | in game `crates` (Eiko's crates.blend) | `G/NewPlayer/Controls/Controls.xml` | See U29. Effort D8 follows /tg/ over cargo.md §5's crowbar-for-everything; owner confirmation still pending there |
| CGO7 | Deliver: drag the crate through the station to the department | must | — | done | — | `P/Entities/Mobs/Species/base.yml` `Puller` | Dragging covered by U7/U29. Hand truck is a later pass (cargo.md §5) |
| CGO8 | Paperwork: check the slip, stamp APPROVED/DENIED, recipient signs, hand in for credits | expected | — | done | in game stamps (`StampAccepted`, `StampDenied`, `StampQM`) | `P/Entities/Objects/Misc/paper.yml` `PaperCargoInvoice` | Ahead of SS14, which only has an invoice label. The /tg/ manifest loop was the owner's pick (cargo-slip-loop decision). It is today's only player-driven income |
| CGO9 | Supply radio: hear pending orders, take requests from the crew | expected | S4 | partial | in game `Headset` | `P/Entities/Clothing/Ears/headsets.yml` `ClothingHeadsetCargo` | `Supply.asset` channel exists and the console speaks on it (`SendDeviceRadio`). The headset requirement waits for S4 gating (U14). There's no cargo headset prefab, only the generic one |
| CGO10 | ⚑ Sell: put goods in a crate on an export pad, credits post to the ledger | expected | S7 | missing | in game (reuse `CargoPad`, `SupplyCrate`) | `G/Cargo/Cargo.xml` (Making Money); `P/Entities/Objects/Specific/Cargo/cargo_pallet.yml` `CargoPallet` | ⚑ cargo.md §6–§7 sends exports out on the cargo shuttle, and §12 leaves the price table to a balancing pass. Shipping them from a pad with no shuttle is the same stand-in the first pass made for delivery, but it changes the design and is the owner's call. Without it the tech has nothing to do once the budget is spent (see Core loop). Needs a price per item (scrap, spare tools, salvage from blasts) |
| CGO11 | Appraisal tool: read an item's sale price | later | MVP3 | missing | none | `P/Entities/Objects/Tools/appraisal.yml` `AppraisalTool` | Only useful once exports exist. If CGO10 lands in MVP2, the pad or console can show the price instead |
| CGO12 | Bounties: a console lists requested goods; crate them up for a bonus | later | MVP3 | missing | — (paper) | `G/Cargo/CargoBounties.xml`; `P/Catalog/Bounties/bounties.yml` (62 bounties); `computers.yml` `ComputerCargoBounty` | Not in cargo.md. Gives the tech a reason to go out and collect things from the station. Needs exports first |
| CGO13 | Cargo shuttle round trip (call, load, return) | later | MVP3 | missing | — | `computers.yml` `ComputerShuttleCargo`; `G/Cargo/Cargo.xml` (Piloting) | cargo.md §6. Waits for the shuttle framework (MVP2 S6 only builds thin evac) |
| CGO14 | Salvage: bring back ore and wrecks to sell | later | MVP4 | missing | SS3D-Art `pickaxe`, `miningdrill`, `orecrate`, `oreredemptionmachine` | `G/Cargo/Salvage.xml` | cargo.md §8: mining is its own design. It's the Salvage Specialist's job |

### Janitor

**Core loop.** In SS14 the janitor walks the station with a cart, mopping puddles of blood and spilled drinks, bagging trash for the disposal chute, putting out wet-floor signs and replacing broken lights. Nobody depends on them directly. Everybody benefits, and other people's fights, meals and spills are where the work comes from. **Finding: in SS3D today the janitor has almost nothing to clean.** Of what the game produces:

- **Blood** decals (`BloodDecalSpawner`) are spawned on each client by `WoundVfx`. They aren't networked, so players see different splatters, and late joiners see none. They're capped at 256 and cleared at round end. Nothing can remove them.
- **Bullet holes** are sent to the clients present at impact (`CombatInteractionNetwork` observers RPC). Late joiners don't see them, and they can't be removed either.
- **Debris** sprites (`DebrisSpriteVfx`) are particles that last about 2.4 s.
- **Glass shards**: the `GlassShard` item exists, but nothing spawns it when a window or bulb breaks.
- **Gone entirely**: puddles and spills (pouring only fills containers), gibs, vomit and litter (nothing is eaten or drunk).
- **Lights** are the one real chore: a shot breaks a bulb, and an empty hand plus a spare bulb replaces it (`LightFixtureBulb`).

So the Janitor needs its mess to be real (JAN2, JAN11) before mopping means anything.

**Slipping: recommendation.** Don't make slipping a `must`, but build one minimal slip rule in the Janitor's slice as `expected` (JAN8). The rule: running onto a wet tile knocks you down for a second or two, reusing the Downed fall. Walking and galoshes are safe. Without it, mopping is purely cosmetic, and the wet-floor sign and galoshes have no reason to exist. With it, a spill is a hazard, mopping trades one hazard for a shorter one, and the sign means something. That's the smallest version of the SS13 janitor loop. Build it as a surface state on the tile that puddles and mopped tiles both set. Soap, banana peels and lube then come for free with the Clown at MVP4 (Decision 3).

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| JAN1 | Join as Janitor: Service + Maintenance access, janitor jumpsuit, galoshes, headset, a janitor closet on the map | must | new slice | missing | in game `Headset`, lobby icon `Janitor.png`; none for the purple jumpsuit (texture recolor) or galoshes | `P/Roles/Jobs/Civilian/janitor.yml` `JanitorGear`; `P/Catalog/Fills/Lockers/service.yml` `FillClosetJanitor` | `JobRoster` lists the job with no role asset. SS14 has its own `Janitor` access; SS3D's `AccessLevel.Service` is enough at MVP2 |
| JAN2 | Mess persists and everyone sees the same mess: blood stays on the floor, on the server, until cleaned | must | new slice | partial | in game (splatter decal textures) | `P/Entities/Effects/puddle.yml` `Puddle`; `P/Reagents/biological.yml` `Blood` | Blood and bullet-hole decals are client-only cosmetics (see Core loop). For cleaning to work they need to be server state per tile (or per decal) that late joiners receive, kept under the decal cap. Without this, nothing else in this table works |
| JAN3 | Mop: wet it in a bucket of water, mop a dirty tile clean | must | new slice | missing | SS3D-Art `mop`, `bucket` | `P/Entities/Objects/Specific/Janitorial/janitor.yml` `MopItem` (`Absorbent`); `P/Entities/Structures/Specific/Janitor/janicart.yml` `MopBucket` | The bucket can be a `SubstanceContainer` holding water. Mopping takes up the mess and leaves the tile wet (JAN8). Emptying the bucket into the in-game `Sink` stands in for SS14's floor drain (SS3D-Art `drain`, later) |
| JAN4 | Trash bag: scoop up small loose items, empty the bag into a disposal chute | expected | new slice | partial | SS3D-Art `trashbag` | `P/Entities/Objects/Specific/Janitorial/trashbag.yml` `TrashBag` | Disposal chutes already take held items (`DisposalBin`). Missing: the bag and a scoop-many verb. Litter is thin (no wrappers, nothing gets eaten): today's trash is dropped gear, broken bulbs and empty magazines (once N2 lands) |
| JAN5 | Replace broken lights: take out the broken bulb, put in a spare | expected | — | done | in game `LightBulb`, `LightTube`, broken variants | `P/Entities/Objects/Tools/light_replacer.yml` `LightReplacer`; `FillClosetJanitor` `BoxLightMixed` | `LightFixtureBulb` with insert/remove interactions. Spares come from cargo's "Lighting replacements" pack, which links the two MVP2 jobs. A spare box in the janitor closet is map content |
| JAN6 | Janitorial cart: carries the bucket, mop, bag and signs; drag it around | expected | new slice | missing | SS3D-Art `janitorialcart` | `janicart.yml` `JanitorialTrolley` | Dragging reuses U7. A storage furniture item with slots |
| JAN7 | Spills: pouring onto the floor or breaking a glass leaves a puddle | expected | new slice | missing | — | `P/Entities/Effects/puddle.yml` `Puddle` | `PourSubstanceInteraction` only pours into containers. Puddles are SS14's main source of mess and a second source here besides blood. Few liquids are around before MVP3 Service, so blood carries MVP2 |
| JAN8 | ⚑ Wet floor: a mopped or spilled tile stays wet for a while; running onto it slips you | expected | new slice | missing | — | `P/Entities/Effects/puddle.yml` `Puddle` (`Slippery`); `P/Reagents/biological.yml` `Blood` (`requiredSlipSpeed`) | ⚑ 3D adaptation: a slip is a short Downed fall, ragdoll or crawl pose, reusing shock-and-downed. No design doc covers slipping or cleaning. See the slipping recommendation above |
| JAN9 | Wet floor sign: put one down to warn people | expected | new slice | missing | SS3D-Art `wetfloorsign` | `janitor.yml` `WetFloorSign` | In SS14 it's only an item (wearable as weak armor). It needs JAN8 to have a purpose |
| JAN10 | Galoshes: no slipping while worn | expected | new slice | missing | none | `P/Entities/Clothing/Shoes/specific.yml` `ClothingShoesGaloshes` | Needs JAN8 |
| JAN11 | Glass shards: breaking a window or bulb drops shards; pick them up or bag them | expected | new slice | partial | in game `GlassShard` | `P/Entities/Objects/Materials/shards.yml` `ShardGlass` | The item prefab exists and is only used as a template for light fixtures. Breaks show particle shards only. SS14 shards cut whoever steps on them barefoot (later) |
| JAN12 | Space cleaner spray: clean a tile from a distance | later | MVP3 | missing | SS3D-Art `spacecleaner` | `P/Entities/Objects/Specific/Janitorial/spray.yml` `SprayBottleSpaceCleaner` | Chemistry refills it in SS14. Also cleans graffiti (no crayons in SS3D) |
| JAN13 | Holographic sign projector | later | MVP4 | missing | SS3D-Art `holographicsignprojector` | `P/Entities/Objects/Devices/holoprojectors.yml` `Holoprojector` | |
| JAN14 | Soap: a slippery item, and scrubs a tile clean | later | MVP4 | missing | SS3D-Art `soap` | `P/Entities/Objects/Specific/Janitorial/soap.yml` `SoapNT` | Comes with the Clown's slipping kit (Decision 3) |
| JAN15 | Mousetraps against kitchen mice | later | MVP4 | missing | SS3D-Art `mousetrap` | `P/Entities/Objects/Devices/mousetrap.yml` `Mousetrap` | No mice in SS3D |

### Assistant

**Core loop.** SS14's Passenger has "no particular job beyond getting lost in maintenance": they roam maintenance with Maintenance access, scavenge tools and insulated gloves, help departments that are short-handed, ask Command over the common radio for more access, build things (a maintenance bar is the guidebook's example), and fight back when someone attacks them. They are also the most common traitor and the crew's spare hands in every emergency. They depend on the Captain (HoP later) for access and on cargo for gear. **Finding:** in SS3D the Assistant spawns with a toolbox and can build, drag, order cargo and roam maintenance, but there's no common radio channel to ask for anything, no maintenance loot to find, and no placed ID console to get access from. Between emergencies the job is "walk around"; the only real content arrives with S5 (traitors) and S7 (cargo).

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| AST1 | Spawn with ID (Maintenance access), headset, grey jumpsuit, toolbox | expected | — | done | in game | `P/Roles/Jobs/Civilian/assistant.yml` `PassengerGear` | Same as C21. Access: Civilian, Maintenance, Crew. SS3D adds a blue toolbox that SS14 doesn't give |
| AST2 | Become Assistant when no preferred job has room; late join as Assistant any time | must | — | done | — | `assistant.yml` (no slot cap) | `JobResolver` fallback and the Join picker ([rounds-lobby](../architecture/systems/rounds-lobby.md)) |
| AST3 | Talk on the common radio channel | must | S4 | missing | — | `headsets.yml` `ClothingHeadsetGrey` (`EncryptionKeyCommon`) | The `Public` channel asset exists but isn't in compose; only Engineering and Security are. The common channel is how an Assistant asks for access, help or a doctor |
| AST4 | Roam maintenance tunnels with Maintenance access | must | — | done | in game | `assistant.yml` `access: Maintenance`; `G/Jobs.xml` | The access works; how much maintenance a map has is a map question |
| AST5 | Scavenge maintenance for tools, insulated gloves and odd gear | expected | S2 | missing | in game: `GloveInsulated`, `crowbars`, `toolboxes`, `flashlights` | `P/Entities/Markers/Spawners/Random/maintenance.yml` `MaintenanceToolSpawner`, `MaintenanceInsulsSpawner`, `MaintenanceFluffSpawner` | No random loot spawner exists in SS3D. This is the core Assistant activity in SS13 and SS14, and the art is already in game |
| AST6 | Help out: repair and build with the toolbox | expected | — | done | in game | `G/Engineering/Construction.xml`; `G/ServerRules/RoleplayRules/RuleR13PerformRole.xml` ("building a maintenance bar") | `construction.md`: "Anyone can build". Same limits as C14 (no recipe browser) |
| AST7 | Order supplies at the cargo console | expected | S7 | done | in game | `computers.yml` `ComputerCargoOrders` | Ordering has no access gate; orders over the threshold wait for the Captain (CAP4). Needs a cargo bay on the MVP2 map |
| AST8 | Get extra access at the ID console | expected | S1 | partial | in game (computer mesh) | `computers.yml` `ComputerId` | Same console as CAP8; at MVP3 the HoP takes it over (HOP1) |
| AST9 | Carry the wounded to medbay, drag crates where they're needed | expected | — | done | — | `species_base.yml` `Puller` | Same as U7 |
| AST10 | Make a makeshift spear from a rod, glass and cable | later | MVP3 | missing | in game `steelrod&makeshiftspears` | `P/Recipes/Construction/weapons.yml` `Spear` | Crafting is a stub awaiting redesign ([crafting](../architecture/systems/crafting.md)) |

## MVP3 jobs

Only the `must` rows: what the job needs before it's worth adding.

### Head of Security

Leads Security: hands out lethals from the armory, directs officers over the Security channel and speaks for Security on the Command channel.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| HOS1 | Spawn as HoS: Security, Command and Armory access; Security and Command headset; sidearm and flash | must | MVP3 | missing | in game `StampHOS`; uniform none in the indexes | `P/Roles/Jobs/Security/head_of_security.yml` `HoSGear`; `heads.yml` `LockerFillHeadOfSecurityNoHardsuit` | No `RoleData`. `id-access.md` §5 already lists the access set |
| HOS2 | Direct officers on Security and relay to Command | must | MVP3 | partial | — | `P/Entities/Clothing/Ears/headsets_alt.yml` `ClothingHeadsetAltSecurity` | Needs radio gating (U14, SEC7) and the Command channel (CAP7) |
| HOS3 | Hold the armory and issue lethal weapons when needed | must | MVP3 | missing | in game M4; SS3D-Art shotguns, `energygun` | `security.yml` `GunSafe*`; `head_of_security.yml` `access: Armory` | ⚑ see WRD2 |

### Warden

Guards the brig and armory: books prisoners in, holds their belongings, sets their sentence on the cell timer and lets them out when it ends.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| WRD1 | Set a sentence on the cell's brig timer; the door opens when it ends | must | MVP3 | missing | none (SS3D-Art `timer` is a handheld assembly part, not a wall timer) | `P/Entities/Structures/Wallmounts/WallmountMachines/timer.yml` `BrigTimer` | Needs the brig cell from SEC6 |
| WRD2 | Keep the armory locked and hand out weapons | must | MVP3 | missing | in game M4; SS3D-Art shotguns | `warden.yml` `access: Armory`; `security.yml` `FillLockerWarden` `DoorRemoteArmory` | ⚑ `id-access.md` §5 gives **every Security Officer** Armory and Evidence Lockup access (`Security.asset` has both bits). In SS14 only the Warden and HoS have Armory. As written, the Warden's and HoS's key-holder role is moot |
| WRD3 | Book a prisoner: store their belongings in a locker, give them back on release | must | MVP3 | partial | in game `SecurityLocker`, `LockerSecure` | `G/Security/Security.xml`; `warden.yml` | Taking items (U8) and lockers (U12) work; dressing the prisoner again needs U9 |
| WRD4 | Criminal records console: Wanted, Detained, Released, with a reason and crime history | must | MVP3 | missing | in game (computer mesh); SS3D-Art `consoles`, screen `consolesecurityrecords` | `computers.yml` `ComputerCriminalRecords`; `G/Security/CriminalRecords.xml` | The Nuke Ops catalog holds criminal records back as Later; promoting it for the Warden is the owner's call |

### Chief Engineer

Leads the engineers and runs the main engine, the one power source a Station Engineer doesn't set up alone. Without an engine, the CE is an engineer with more access.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CE1 | Head role: Command plus all Engineering access, Command and Engineering channels | must | MVP3 | missing | in game (white hardhat in SS3D-Art `hardhats`) | `P/Roles/Jobs/Engineering/chief_engineer.yml` `ChiefEngineer` | No role asset; access bits and channels exist |
| CE2 | Start and keep a main engine running (the station's long-term power) | must | MVP3 | missing | SS3D-Art `emitter`, `fieldgenerator`, `particleaccelerator`, `singularityseed`, `radiationcollector`, `supermatercrystal`, `thermalelectricgenerator`; no reactor model | `G/Engineering/AME.xml`, `G/Engineering/SingularityEngine.xml`; `P/Entities/Structures/Power/Generation/ame.yml` `AmeController` | ⚑ `electricity.md` §2 makes the reactor (throttle, fuel, heat) a later pass and puts singularity, supermatter and tesla out of scope. Art exists for the SS13 engines but not for SS3D's reactor |

### Atmospheric Technician

Keeps the air supply, distribution and waste lines running, and recovers rooms after breaches, fires and gas leaks. SS3D's atmos machinery is already deep enough for the routine; canisters, pipe laying and fire control are what's missing.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| ATM1 | Run the supply network: pumps, valves, filters, mixers, meters | must | — | done | in game `pipemachinery` | `G/Engineering/AtmosphericsSystems.xml`; `P/Entities/Structures/Piping/Atmospherics/binary.yml` `GasPressurePump`; `trinary.yml` `GasFilter`, `GasMixer` | Atmos machinery plan; the `classic-ministation` air chamber |
| ATM2 | Set an air alarm's preset per room (filter, siphon, refill, panic) | must | — | done | in game `vent&scrubber` | `G/Engineering/AirAlarms.xml`; `P/Entities/Structures/Wallmounts/WallmountMachines/air_alarm.yml` `AirAlarm` | #285 |
| ATM3 | Read the gas in a room or pipe with a handheld analyzer | must | MVP3 | missing | SS3D-Art `atmosphericanalyzer` | `P/Entities/Objects/Specific/atmos.yml` `GasAnalyzer` | ⚑ `atmospherics.md` reads gas from gauges on devices (meters, pumps) and has no handheld analyzer. Owner to confirm a handheld one is wanted |
| ATM4 | Portable canisters on connector ports (fill, empty, swap) | must | MVP3 | missing | SS3D-Art `canisters`, `largecanisters`, `portableairpump`, `portableairscrubber` | `G/Engineering/GasCanisters.xml`; `P/Entities/Structures/Storage/Canisters/gas_canisters.yml` `AirCanister`; `binary.yml` `GasPort` | Designed in `atmospherics.md` §6 (connector ports); no code |
| ATM5 | Lay and re-route pipes | must | MVP3 | missing | in game `atmosphericpipes`; SS3D-Art `rapidpipingdevicerpd` | `G/Engineering/Pipes.xml`; `pipes.yml` `GasPipeStraight` | Shared with ENG10 |
| ATM6 | Contain a plasma fire: firelocks seal the room, then siphon or extinguish | must | MVP3 | missing | SS3D-Art `firelock`, `fireextinguishercabinet`; in game `fire-extinguisher` | `G/Engineering/Fires.xml`; `P/Entities/Structures/Doors/Firelocks/firelock.yml` `Firelock` | ⚑ `atmospherics.md` §12 puts firefighting equipment (extinguishers, fire doors) out of scope. The 11 `FireAlarm` wall mounts on `classic-ministation` are set dressing: no code reads them. Extinguisher is U26 |

### Chief Medical Officer

Leads the doctors, watches the crew's condition and decides who gets treated first. In SS14 the CMO's extras are a handheld crew monitor and a hypospray, so this job only adds something once DOC7 and chemistry exist.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CMO1 | Head role: Command plus all Medical access, Command and Medical channels | must | MVP3 | missing | in game (`Medical.fbx` garments) | `P/Roles/Jobs/Medical/chief_medical_officer.yml` | No role asset |
| CMO2 | Track the crew's condition from a handheld crew monitor | must | MVP3 | missing | none | `P/Entities/Objects/Specific/Medical/handheld_crew_monitor.yml` `HandheldCrewMonitor` | ⚑ Same as DOC7 (`pda.md` §5) |

### Chemist

Turns raw reagents into medicine (pills, syringes and bottles) that medbay uses. It needs the chemistry depth that MVP2 defers: dispensing, packaging, and medicine that acts in the bloodstream.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CHM1 | Dispense base reagents into a beaker from a chem dispenser | must | MVP3 | missing | in game `chemicaldispenser`; SS3D-Art `beakers` | `G/Medical/Chemist.xml`; `P/Entities/Structures/Dispensers/chem.yml` `ChemDispenser` | The dispenser on `classic-ministation` is set dressing. `SubstanceContainer` vessels exist |
| CHM2 | Mix and heat reagents to make a medicine | must | MVP3 | partial | SS3D-Art `chemicalheater`, `chemicalheaterv2` | `P/Entities/Objects/Specific/Chemistry/chemistry.yml` `Beaker` | Substances foundation: pouring triggers fixed-ratio reactions, and containers have a temperature. There's no heater machine and no medicine recipes |
| CHM3 | Package medicine into pills, bottles and syringes | must | MVP3 | missing | SS3D-Art `chemmaster3000`, `pills`, `syringe` | `P/Entities/Structures/Machines/chem_master.yml` `ChemMaster` | |
| CHM4 | Medicine acts in the patient's bloodstream (metabolism, overdose) | must | MVP3 | missing | — | `G/Medical/Medicine.xml` | `chemistry.md` §8 feeds `health.md`'s systemic pools. DOC11 and CMO hypospray depend on it |

### Paramedic

Finds the downed and the dead anywhere on or around the station, including in space, and brings them to medbay. Dragging already works; finding the patient, a bed to roll them on, and EVA gear are missing.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| PAR1 | Locate the injured (handheld crew monitor) | must | MVP3 | missing | none | `handheld_crew_monitor.yml` `HandheldCrewMonitor` | ⚑ Same as DOC7 |
| PAR2 | Move a patient on a roller bed | must | MVP3 | partial | SS3D-Art `rollerbed` | `P/Entities/Structures/Furniture/rollerbeds.yml` `RollerBed` | Dragging (U7) covers the basic move. A roller bed needs buckling (U23) plus a draggable bed |
| PAR3 | Bag a body and carry it | must | MVP3 | missing | SS3D-Art `bodybag` | `P/Entities/Objects/Specific/Medical/morgue.yml` `BodyBag` | DOC12 |
| PAR4 | Retrieve a body from space in an EVA suit | must | MVP3 | partial | none (crew EVA suit) | `P/Entities/Clothing/OuterClothing/softsuits.yml` `ClothingOuterHardsuitVoidParamed` | Zero-g movement (U31) and magboots work; there's no crew EVA suit. Shared with ENG12 |

### Quartermaster

Runs cargo: approves orders and decides how the budget is spent, and earns it back through exports and the cargo shuttle.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| QM1 | Join as Quartermaster with cargo-budget approval access | must | MVP3 | missing | in game `StampQM`; none for a QM jumpsuit or cap | `P/Roles/Jobs/Cargo/quartermaster.yml` `QuartermasterGear` | Set `SupplyCatalog.ApprovalAccess` to the QM's access (cargo system map extension point). Command keeps it too (cargo.md §3) |
| QM2 | Approve or deny orders at the console | must | — | done | in game | `computers.yml` `ComputerCargoOrders` | Works today for any Command ID |
| QM3 | Earn the budget back: exports and the cargo shuttle | must | MVP3 | missing | — | `G/Cargo/Cargo.xml` | CGO10 + CGO13. Without income, a QM only rations the stipend |

### Head of Personnel

Runs the ID console: grants and revokes access, changes jobs, and issues new IDs for late joiners and crew who lost theirs.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| HOP1 | Grant and revoke a crew member's access at the ID console | must | MVP3 | partial | in game (computer mesh); SS3D-Art `consoles` | `computers.yml` `ComputerId` | Same as CAP8: the code and Change ID gate exist, no placed console |
| HOP2 | Change someone's job: new job title on the ID and the crew manifest | must | MVP3 | missing | — | `computers.yml` `ComputerId`; `L/job/job-description.ftl` `job-description-hop` | The console reads `CrewRecord.JobName` but can't change it |
| HOP3 | Issue a new or replacement ID card | must | MVP3 | missing | in game `IDCard` | `heads.yml` `LockerFillHeadOfPersonnel` `BoxID` | No blank card and no way to bind a card to a record from the console |
| HOP4 | Spawn as HoP: Command, Change ID and EVA access; Command headset | must | MVP3 | missing | in game `StampHOP`; uniform none in the indexes | `P/Roles/Jobs/Command/head_of_personnel.yml` `HoPGear` | No `RoleData`. `id-access.md` §5 already lists the access set |

### Science (no design yet)

SS3D has no science design. `ai-cyborgs.md` covers only robotics' end product (chassis fabrication through `crafting.md` §3's fabricator pattern), and the INDEX's `rd-material-economy` row says "none yet". **SS14's loop:** scientists earn research points by studying xenoarchaeology artifacts (trigger a node, analyze it, collect points) and anomalies (scan, contain, harvest). The R&D console spends points on a tiered tech tree, and unlocked recipes print at the protolathe, autolathe, circuit imprinter and exosuit fabricator, using materials from cargo and salvage. Robotics turns those prints into cyborgs and mechs. **A design would need to settle:**

1. What scientists do to earn points: a hands-on activity with some risk (SS14 uses artifacts and anomalies). A passive server tick isn't enough.
2. What the tech tree unlocks that other departments notice: better tools, medicine machines, weapons for Security.
3. A lathe that prints from real material stock. This is `crafting.md`'s fabricator, currently a stub, and it shares the materials economy with cargo.
4. How robotics hands off to `ai-cyborgs.md` (chassis fabrication) and who installs a brain.
5. Hazard and sabotage hooks, so a traitor scientist has something to misuse.

### Research Director

Leads science and decides what to research; the department's tech choices flow through them.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| RD1 | Head role: Command plus all Research access, Command and Science channels | must | MVP3 | missing | none (no science or RD garments) | `P/Roles/Jobs/Science/research_director.yml` | A Science channel asset exists |
| RD2 | Choose research to unlock at the R&D console | must | MVP3 | missing | SS3D-Art `consoles`, `server` | `G/Science/Technologies.xml`; `P/Entities/Structures/Machines/Computers/computers.yml` `ComputerResearchAndDevelopment`; `P/Entities/Structures/Machines/research.yml` `ResearchAndDevelopmentServer` | No design (see above) |

### Scientist

Earns research points by experimenting, then prints what was unlocked for the rest of the station.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| SCI1 | Earn research points by studying an artifact or anomaly | must | MVP3 | missing | none (no artifact, anomaly or analyzer model) | `G/Science/Xenoarchaeology.xml`, `G/Science/AnomalousResearch.xml`; `P/Entities/Structures/Machines/artifact_analyzer.yml` `MachineArtifactAnalyzer` | No design |
| SCI2 | Print unlocked items at a lathe from materials | must | MVP3 | missing | SS3D-Art `protolathe`, `autolathe`, `autolathe&protolathev2`, `circuitboards` | `P/Entities/Structures/Machines/lathe.yml` `Protolathe`, `Autolathe` | `crafting.md` §3 fabricator; crafting is a stub awaiting redesign |
| SCI3 | Science headset, channel and Research access | must | MVP3 | missing | in game `Headset` (recolour); no science garments (only the `LabCoat` in game) | `P/Roles/Jobs/Science/scientist.yml` | |

### Bartender

Mixes drinks from dispensers for the crew at the bar. Drinks have effects (alcohol makes you drunk), and the bar is the crew's social hub.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| BAR1 | Join as Bartender; a bar on the map | must | MVP3 | missing | in game `TileBar`, `DinnerBooth`, tables; SS3D-Art `barsigns` | `P/Roles/Jobs/Civilian/bartender.yml` | |
| BAR2 | Dispense drinks from a booze or soda dispenser into a glass | must | MVP3 | missing | in game `TableBoozeDispenser`, `boozedispenser` (decorative: no dispensing script); SS3D-Art `drinkingglass`, `drinkingglassset`, `wineglass` | `P/Entities/Structures/Dispensers/booze.yml` `BoozeDispenser`; `soda.yml` `SodaDispenser` | The prefab has only tile, selection and integrity components |
| BAR3 | Mix: pour drinks together into a cocktail | must | MVP3 | partial | SS3D-Art `cocktailshaker` | `P/Entities/Objects/Consumable/Drinks/drinks_special.yml` `DrinkShaker` | `PourSubstanceInteraction` and `ReactionResolver` already do fixed-ratio reactions. Drink recipes are content |
| BAR4 | Drink it, and alcohol has an effect (drunk) | must | MVP3 | missing | — | `P/Reagents/Consumable/Drink/alcohol.yml` `Ethanol` | No drinking verb, no metabolism (`ReagentDefinition.MetabolismRate` exists, but the bloodstream is deferred). This is the gate's reason ("drinks with effects") |

### Chef

Cooks meals from cargo and botany ingredients and feeds a crew that gets hungry over the shift.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| CHF1 | Join as Chef; a kitchen on the map | must | MVP3 | missing | in game `TileKitchen`, `Microwave`, `KitchenKnife`; SS3D-Art `oven`, `stove`, `fridge` | `P/Roles/Jobs/Civilian/chef.yml` | |
| CHF2 | Eat food; hunger builds over the shift and food relieves it | must | MVP3 | missing | in game `DonkPocket`; SS3D-Art `bread`, `meatpatty`, `pizza`, `cookies` and more | `P/Entities/Mobs/Species/base.yml` `Hunger` | No eating verb or hunger. The HUD alert stack already leaves a hunger slot. Without hunger, cooking is decoration |
| CHF3 | Cook: put ingredients in the microwave or oven, get a meal from a recipe | must | MVP3 | missing | in game `Microwave` (decorative), SS3D-Art `oven`, `foodprocessor` | `P/Entities/Structures/Machines/microwave.yml` `KitchenMicrowave`; `G/Service/FoodRecipes.xml` | Rides the crafting/fabricator redesign or a recipe table of its own |
| CHF4 | Prepare ingredients: slice with a knife | must | MVP3 | missing | in game `KitchenKnife`; SS3D-Art `kitchenknifeset` | `G/Service/Chef.xml` | |

### Botanist

Grows plants in hydroponics trays and supplies the Chef and Bartender with produce.

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| BOT1 | Join as Botanist; hydroponics on the map | must | MVP3 | missing | in game `JumpsuitBotany`, `TileGrass`, `TileDirt1` | `P/Roles/Jobs/Civilian/botanist.yml` | Botanist is missing from `JobRoster` (the lobby's roster list) entirely |
| BOT2 | Plant a seed in a tray | must | MVP3 | missing | SS3D-Art `hydroponicstray`, `seedpacketold`, `dirtmound` | `P/Entities/Structures/hydro_tray.yml` `hydroponicsTray`; `P/Entities/Objects/Specific/Hydroponics/seeds.yml` | |
| BOT3 | Tend it: water and nutrients; it grows in stages and dies if neglected | must | MVP3 | missing | SS3D-Art plant models (`wheat`, `potatos`, `cabbage`, `carrots&parsnip`, `melons`, `bananas` and more); `spade`, `cultivator` | `G/Service/Botany.xml` | Water reuses substance containers |
| BOT4 | Harvest produce and hand it to the kitchen or bar | must | MVP3 | missing | SS3D-Art produce (`potatos`, `eggplant`, `watermelonv2`, `bananaold`) | `P/Entities/Objects/Consumable/Food/produce.yml` | Feeds CHF2–CHF3 and BAR2 |

## MVP4 jobs

One line each: what the job does and the main system it waits for.

- **Station AI:** watches the station through cameras, opens doors and runs room devices under its laws, and talks on its own channel. Missing: the camera network and the remote control surface over Area devices (`ai-cyborgs.md` §2–§4), plus physical law modules. There's no architecture entry yet. Art: SS3D-Art `aicore`, `aicoreretro`, `holopad`; the AI channel asset exists.
- **Cyborg:** a player in a robot chassis that uses module tools from a radial and recharges at a dock, bound by the AI's laws. Missing: the silicon body model (EMP pool, welder and cable repair, module tools; `ai-cyborgs.md` §6) and chassis fabrication (crafting's fabricator). Art: SS3D-Art `standardcyborg`, `engineeringcyborg`, `medicalcyborg`, `janitorcyborg`, `peacekeepercyborg`, `supplycyborg`, `cyborgchargingstation`; `EngineeringBorg.prefab` is in game with only an animator (`EngineerBorgAnimatorController`), no gameplay.
- **Detective:** investigates crime scenes and names the culprit for Security (`P/Roles/Jobs/Security/detective.yml`, `G/Security/Forensics.xml`). The missing system is forensics: fingerprints, fibers and a forensic scanner, which are on the Nuke Ops Later list. Art: SS3D-Art `detectivesrevolvers`; no forensic scanner model was found.
- **Lawyer:** represents prisoners and runs trials (`P/Roles/Jobs/Civilian/lawyer.yml`, `G/ServerRules/SpaceLaw/SpaceLaw.xml`). The missing system is a legal process to work inside: Space Law, sentences (WRD1) and criminal records (WRD4). Paper and stamps already work. Art: SS3D-Art `briefcases`.
- **Salvage Specialist:** flies out to wrecks and asteroids for ore and loot to sell through cargo. Missing: shuttles and off-station travel, plus mining (cargo.md §8 defers it to its own design). Tools are in SS3D-Art (`pickaxe`, `miningdrill`, `oreredemptionmachine`).
- **Clown:** entertains and pranks with the bike horn (in game `BikeHorn`), banana peels and soap. Missing: slipping. JAN8's slip rule covers most of it.
- **Mime:** a no-speech roleplay rule plus invisible-wall powers. Missing: a speech block on the role and a placeable invisible-wall action. The mime stamp is in game.
- **Chaplain:** runs the chapel and blesses things. Missing: a chapel, the bible and holy water; it's mostly flavor (SS3D-Art `bibles`).
- **Librarian:** writes and lends books. Missing: books as bound paper; the [paper](../architecture/systems/paper.md) system already handles writing (SS3D-Art `books`, `bookshelves`).
- **Musician:** plays instruments for the crew. Missing: a playable-instrument system; only the boombox and jukebox play audio (SS3D-Art `acousticguitar`, `violin`, `piano`, `electricguitars`).
- **Reporter:** writes news and takes photos. Missing: a newscaster network and a camera that takes photos (SS3D-Art `newscaster`, `polaroidcamera`, `newspaper`).
- **Psychologist:** talks crew through stress. Missing: any mood or mental-state system to treat; mostly roleplay.
- **Service Worker:** a generic helper behind the bar and in the kitchen. Missing: the Bartender and Chef systems (BAR, CHF) it helps with.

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
8. ~~**Random station events (ENG14).**~~ **Decided: fuel first, then a few events.** First the Engineer's shift opener: SMES partly charged, generators that burn fuel sheets, solars on the map (ENG1–ENG3, already in `electricity.md`). Then three events that reuse existing systems: an APC breaker flips, a gas leak, a small meteor breach. The events need a section in `round-config.md`.
9. ~~**Crew monitor (DOC7, CMO2, PAR1).**~~ **Decided: medical HUD at MVP2, crew monitor at MVP3.** The HUD is named in `examine.md` and is a recolour of the Security HUD. The crew monitor shows name, status and room, without coordinates, which stays inside what `pda.md` §5 defers.
10. ~~**Exports from a pad (CGO10).**~~ **Decided: yes, until the cargo shuttle exists.** The same stand-in the first pass made for delivery; a small first price table (scrap, sheets, salvaged parts). Changes `cargo.md` §6–§7 for the first pass.
11. ~~**Cleaning and slipping (JAN2, JAN8).**~~ **Decided: both, minimal.** Blood, puddles and glass shards become per-tile server state that late joiners receive, and mopping removes them. Running onto a wet tile drops you into the Downed fall briefly; walking or galoshes keep you safe, as in /tg/. Needs a new design doc (`cleaning.md`) before the Janitor's slice.
12. ~~**Cryo.**~~ **Decided: two machines.** The healing cryo pod (/tg/'s cryo cell) arrives at MVP3 with chemistry and uses the in-game `cryotube`. `cryogenics.md`'s leave-the-round machine is called **cryostorage**.
13. **Main engine (CE2, MVP3).** **Recommended, awaiting the owner: the supermatter.** Every /tg/ station map runs one (Delta, IceBox, Kilo, Meta, Nebula, Tram). SS3D-Art has `supermatercrystal`, `emitter`, `emitterreflectors`, `radiationcollector` and `teslacoil`, and the cooling loop runs on atmos machinery SS3D already has. SS3D-Art also has complete singularity and tesla sets (`singularityseed`, `particleaccelerator`, `fieldgenerator`) and a `thermalelectricgenerator`. The reactor `electricity.md` §2 designs is the only engine with no art. Choosing the supermatter changes `electricity.md` §2, which rules it out.
14. ~~**Handheld gas analyzer (ATM3).**~~ **Decided: yes, at MVP3.** Gauges stay the main readout; SS3D-Art has `atmosphericanalyzer`.
15. ~~**Firelocks and extinguishers (ATM6).**~~ **Decided: in scope.** The extinguisher stays after Playtest 1 (U26); firelocks at MVP3, closing on heat, cold or the fire alarm as in /tg/ (`firedoor.dm` `check_atmos`). A breached room closes them because venting to space chills it; there's no pressure trigger. Changes `atmospherics.md` §12.

## Maintenance

Update a row's **SS3D** column when its work ships, as part of `update-system-docs`. Gates stay proposals until the owner assigns them. Add a row only with an SS14 source or an owner decision.
