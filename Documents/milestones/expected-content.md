> Purpose: the minimum set of player interactions a Nuclear Operatives round should have, from /tg/station as the default gameplay spec and SS14 as the source for item lists, crossed against what SS3D has and what art exists
> Status: draft — tiers reviewed by the owner 2026-11-18; the **Gate** column is an agent proposal (2026-11-30) awaiting the owner
> Owner sign-off: —
> Scope: Nuke Ops round, operatives and the five MVP1 crew jobs, plus the universal verbs both sides use
> Sources: SS14 `space-wizards/space-station-14` at `466d113` (2026-11-18): `Resources/Prototypes`, `Resources/ServerInfo/Guidebook`, `Resources/Locale/en-US`. SS3D audit of `develop` as of `5e7bb867d`; rows updated for PRs merged through `c5e48c62d` (2026-11-30).

# Expected content: Nuclear Operatives

This is the backlog the milestones draw from: the gap between what SS3D does today and what a Nuke Ops round needs, broken down by gate. A gate doc says *when* something has to work. This catalog says *what players expect to be able to do*, so that agents can pick work that serves the round without the owner specifying each item. A row that isn't `done` and is assigned to the current gate is a candidate for the next piece of work. Anything outside this catalog is dilution unless the owner says otherwise.

**How to read a row**

- **Tier.** `must`: the round feels broken or not like SS13/SS14 without it. `expected`: players notice it's missing in their first round or two. `later`: nice to have. The tiers are proposed from SS14 and await the owner's review.
- **Gate.** When the row is needed; see [Gates](#gates). `—` means the row is done or dropped. **Assigning a gate is the owner's call**; an agent proposes, as for any change to a finish line. The tier says what players expect; the gate says when it's needed.
- **SS3D.** `done` means the code path exists. `partial` means the verb exists with a gap, named in the note. `missing` means there's no code for it.
- **Art.** `in game` means a prefab already uses it, `SS3D-Art` means the model is in [art-available-for-import.json](../art-available-for-import.json), `none` means no art was found, and `—` means none is needed.
- **SS14.** A path relative to the SS14 repo (`P/` = `Resources/Prototypes/`, `G/` = `Resources/ServerInfo/Guidebook/`), with a prototype id where there is one.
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

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| N1 | Spawn geared: hardsuit, internals, magboots, gun, tools | must | — | done | in game | `P/Roles/Antags/nukeops.yml` `SyndicateOperativeGearFullNoUplink` | SS3D: survival gear, full toolbelt and a Stechkin sidearm; the C-20r, C4, minibomb and bomb beacon are bought on the uplink (N12, RE-SS3D/SS3D#1550) |
| N2 | Spare magazines in the kit | must | PT1: weapons | missing | none (magazine models only in reload animations) | `P/Catalog/UplinkCatalog/ammo.yml` | `antagonist-content.md` §6 first pass promises spare magazines; no loadout carries one. Blocked on M1c physical magazines |
| N3 | Pinpointer toward the disk | must | PT1: pinpointer | missing | SS3D-Art `locator` | `P/Entities/Objects/Devices/pinpointer.yml` `PinpointerSyndicateNuclear` | `antagonist-content.md` §6 **first pass** says every operative carries one; MVP1 calls it "thin". 3D form decided 2026-11-18: a HUD compass shown while the pinpointer is in hand (Decision 2). Planned as MVP1 M14 in its own PR |
| N4 | Team radio channel | expected | Station: radio | missing | — | `P/Roles/Antags/nukeops.yml` `ClothingHeadsetAltSyndicate` | Operatives spawn with no headset. Needs radio gating (U14) to be meaningful |
| N5 | Briefing and objective on spawn | expected | — | done | — | `L/…/preset-nukeops.ftl` `nukeops-briefing` | M4 squad draw and briefing |
| N6 | Role split: Commander, Corpsman, Operative | expected | Unscheduled | missing | — | `P/Roles/Antags/nukeops.yml` `NukeopsCommander`, `NukeopsMedic` | Corpsman kit (N7) and the war declarator (N13) hang off it |
| N7 | Corpsman medical kit | expected | Unscheduled | missing | partial (hypospray in SS3D-Art) | `nukeops.yml` `SyndicateOperativeMedicFull` | Needs N6 |
| N8 | Take the disk, load it into the nuke | must | — | done | in game | `P/Entities/Structures/Machines/nuke.yml` `diskSlot` | |
| N9 | Arm the nuke, countdown, station-wide announcement | must | — | done | in game | `nuke.yml` `alertLevelOnActivate: DeltaNuke` | SS3D: 3 min; SS14: 300 s |
| N10 | Enter the nuke code; anchor the nuke | dropped | — | missing | — | `L/nuke/nuke-component.ftl` | Owner decided 2026-11-18: keep SS3D's rule from `antagonist-content.md` §6, a plain timed charge with no code or anchoring (Decision 5) |
| N11 | Detonation ends the round with a result screen | must | — | done | — | `preset-nukeops.ftl` | M4/M5 |
| N12 | Uplink with telecrystals: open, browse, buy | must, after Playtest 1 | — | done | in game | `P/Entities/Objects/Specific/syndicate.yml` `BaseUplinkRadio40TC`; `P/Catalog/UplinkCatalog/` | Owner decided 2026-11-18 (Decision 4): a standalone uplink item that opens a machine-interface panel. This deviates from `antagonist-content.md` §4, which puts it in a PDA tab, until the PDA exists. Shipped in RE-SS3D/SS3D#1550 |
| N13 | Declare war (+40 TC, crew warned, departure delayed) | later | Unscheduled | missing | none | `P/Entities/Objects/Devices/Syndicate_Gadgets/war_declarator.yml` | Owner decided 2026-11-18: later, with the shuttle (Decision 6) |
| N14 | Uplink stock: firearms, ammo, explosives, melee, wearables, medicine | must, after Playtest 1 | After PT1 | partial | SS3D-Art `bulldogshotgun`, `l6`, `energyswords`, `fraggrenades`, `riotshield`; in game: C20R, C4, minibomb, Syndicate bomb | `P/Catalog/UplinkCatalog/*.yml` | The uplink sells a first stock from its `UplinkCatalog` (RE-SS3D/SS3D#1550). Most iconic SS14 items have SS3D-Art models but aren't listed yet |
| N15 | Start off-station and travel in (shuttle) | later | Unscheduled | missing | — | `computers.yml` `ComputerShuttleSyndie` | Owner decided 2026-11-18: later; shuttles are MVP2 and a spawn pad stands in (Decision 6) |
| N16 | Jetpack through vacuum | later | Unscheduled | missing | none (only a game-icons SVG, no 3D model) | `P/Catalog/UplinkCatalog/wearables.yml` `UplinkJetpack` | Owner: now if art exists. It doesn't, so it waits for a model. Zero-g movement (U31) covers moving without one (Decision 6) |
| N17 | Toggle hardsuit helmet | expected | Unscheduled | missing | in game | `P/Actions/types.yml` `ActionToggleSuitPiece` | SS3D seals hardsuit + helmet as separate items |
| N18 | Syndicate bomb: place, set timer, defuse | later | — | done | in game | `P/Entities/Structures/Machines/bombs.yml` `SyndicateBomb` | Ahead of SS14's tier |

## Crew by job

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| C1 | Captain: hold or hide the disk | must | — | done (vault) | in game | `P/Catalog/Fills/Lockers/heads.yml` `LockerFillCaptainNoLaser` | SS14 puts it in the Captain's locker; SS3D design puts it in the vault. Both work |
| C2 | Captain: own pinpointer to find the disk again | expected | PT1: pinpointer | missing | SS3D-Art `locator` | `heads.yml` `PinpointerNuclear` | Same item as N3 |
| C3 | Captain: broad access ID | expected | — | done | — | `P/Roles/Jobs/Command/captain.yml` | Command access; not re-verified in code |
| C4 | Captain: station announcement from a console | expected | Unscheduled | missing | SS3D-Art `consolecmd`, `requestconsole` | `computers.yml` `ComputerComms` | Only server-side station cues exist |
| C5 | Security: fire and reload | must | — | done | in game | `P/Entities/Objects/Weapons/Guns/Pistols/pistols.yml` | |
| C6 | Security: spare magazine in kit | expected | PT1: weapons | missing | none | `P/Roles/Jobs/Security/security_officer.yml` | Same blocker as N2 |
| C7 | Security: handcuff someone | expected, after Playtest 1 | Station: traitor + arrest | missing | SS3D-Art `handcuffs`, `cablerestraints` | `P/Entities/Objects/Misc/handcuffs.yml` | MVP1 defers handcuffs to MVP2, but `antagonist-content.md` §6 gives crew the win when every operative is "dead or restrained". Owner decided 2026-11-18: after Playtest 1, with U9 (Decision 3) |
| C8 | Security: stun baton knockdown | expected | PT1: weapons | partial | in game | `P/Entities/Objects/Weapons/security.yml` `Stunbaton` | Awaits the owner's hand test (M1c) |
| C9 | Security: flash | expected | Unscheduled | missing | SS3D-Art `flash` | `security.yml` `Flash` | |
| C10 | Security: armory with lethal guns | expected | PT1: weapons | missing | in game (M4), SS3D-Art shotguns | `P/Catalog/Fills/Lockers/security.yml` | M1c open: the M4 in an armory |
| C11 | Engineer: seal a hull breach | must | — | done | in game | `G/Engineering/ExpandingRepairingStation.xml` | |
| C12 | Engineer: refill a spaced room | expected | — | done | in game | `G/Engineering/Spacing.xml` | Air alarm + supply network (#285) |
| C13 | Engineer: spawn with a tool belt | expected | — | done | in game | `P/Catalog/Fills/Items/belt.yml` `ClothingBeltUtilityEngineering` | |
| C14 | Engineer: build from a construction list | expected | Unscheduled | partial | — | `G/Engineering/Construction.xml` | SS3D: radial "Construct X" per target, no recipe browser |
| C15 | Engineer: open a wire panel; cut, mend, pulse | later | Unscheduled | missing | — | `G/Engineering/WirePanels.xml` | `hacking-interface.md` is deferred |
| C16 | Doctor: scan a patient with a health analyzer | must | — | done | in game `healthscanner` | `P/Entities/Objects/Specific/Medical/healthanalyzer.yml` | Live vitals scan shipped in RE-SS3D/SS3D#1544 |
| C17 | Doctor: treat brute and burn | must | — | done | in game | `healing.yml` `Brutepack` | Patches + dressings |
| C18 | Doctor: stop bleeding with gauze | expected | — | done | in game | `healing.yml` `Gauze` | |
| C19 | Doctor: defibrillate | expected | — | done | in game | `P/Entities/Objects/Specific/Medical/defib.yml` | |
| C20 | Anyone: emergency medipen on a critical body | expected | Unscheduled | missing | SS3D-Art `hypospray`; no medipen model | `hypospray.yml` `EmergencyMedipen` | |
| C21 | Assistant: spawn with ID, headset, maintenance access | expected | — | done | in game | `P/Roles/Jobs/Civilian/passenger.yml` | |

## Universal

| Id | Interaction | Tier | Gate | SS3D | Art | SS14 | Note |
|---|---|---|---|---|---|---|---|
| U1 | Move, walk/run toggle, sprint | must | — | done | — | `G/NewPlayer/Controls/Controls.xml` | M1m |
| U2 | Pick up, drop, swap hands, use in hand | must | — | done | — | `Controls.xml` | |
| U3 | Use a held item on a target | must | — | done | — | `Controls.xml` | |
| U4 | Throw an item | must | — | done | — | `Controls.xml` | Throw mode (R) |
| U5 | Examine, including a body's wounds | must | — | done | — | `P/Entities/Mobs/base.yml` `Examiner` | |
| U6 | Combat mode, melee, shoot | must | — | done | — | `P/Body/species_base.yml` `CombatMode` | Help/Harm intent (F) |
| U7 | **Pull and drag a body or object** | must | PT1: drag + zero-g | done | — | `species_base.yml` `Puller` | MVP1 M15 ([plan](../archive/plans/drag-and-zero-g.plan.md)): anyone can be dragged on a rope (standing, SSD, Downed, Critical, dead) plus lockers, girders, the bomb and crates; a standing player breaks free by moving. Owner decided 2026-11-18: `must` (Decision 1). Mechanics only: drag animations are follow-up work |
| U8 | Strip: take from another body | must | — | done | — | `species_base.yml` `Stripping` | Search + Take |
| U9 | Strip: put an item on another body | expected, after Playtest 1 | Station: traitor + arrest | missing | — | `Controls.xml` (strip menu) | Dress, put on a mask, cuff. Lands with C7 (Decision 3) |
| U10 | Open doors with ID access | must | — | done | in game | `G/Engineering/Airlocks.xml` | |
| U11 | Pry an unpowered airlock with a crowbar | expected | — | done | — | `P/Entities/Objects/Tools/crowbars.yml` `Prying` | MVP1 M12; shipped in RE-SS3D/SS3D#1561 with tgstation's unpowered rule |
| U12 | Open, close and lock lockers | expected | — | done | in game | `Controls.xml` | |
| U13 | Local speech, whisper, shout | must | — | done | — | `G/NewPlayer/Controls/Radio.xml` | |
| U14 | Radio over a headset, channels by key | must | Station: radio | partial | — | `Radio.xml` | Sends, but the headset requirement is data only ("until MVP2 gating") |
| U15 | Emote by text or menu | expected | Unscheduled | partial | — | `P/Voice/speech_emotes.yml` | Emotes render, but no player trigger was found |
| U16 | Toggle internals | must | — | done | — | `P/Actions/internals.yml` | |
| U17 | Decompression vents air and pulls bodies | must | — | done | — | `G/Engineering/Spacing.xml` | M8 |
| U18 | Breathing and suffocation | expected | — | done | — | `species_base.yml` `Respirator` | |
| U19 | Equip and unequip clothing slots | expected | — | done | — | `Controls.xml` | |
| U20 | Open backpack and belt | expected | — | done | — | `Controls.xml` | |
| U21 | Crawl when downed | expected | — | done | — | `species_base.yml` `Crawler` | M1s |
| U22 | Lie down or rest by choice | expected | Unscheduled | missing | — | not found in SS14 prototypes | Owner decided 2026-11-18: `expected`, reusing the Downed crawl pose (Decision 7). Playing dead is classic SS13 |
| U23 | Buckle to a chair or bed | expected | Unscheduled | partial | in game: chairs, beds; SS3D-Art `shuttleseat`, `stools` | `species_base.yml` `Buckle` | `SitInteraction` exists, but no prefab has a `SeatAnchor` |
| U24 | Bleed, go critical, die | expected | — | done | — | `P/Entities/Mobs/base.yml` `Bloodstream`, `MobThresholds` | |
| U25 | Catch fire; stop, drop and roll | expected | Unscheduled | unverified | — | `base.yml` `Flammable` | The flamethrower and napalm exist; burning bodies not checked |
| U26 | Fire extinguisher | expected | After PT1 | missing | in game `fire-extinguisher`; SS3D-Art cabinets | `P/Entities/Objects/Misc/fire_extinguisher.yml` | SS14 rates it `later`; with a flamethrower in the arsenal it's `expected` here. In the MVP1 feel pass |
| U27 | Station alert level on nuke arm | expected | Unscheduled | partial | — | `nuke.yml` `DeltaNuke` | Announcement only; no alert state or lighting change |
| U28 | Observe as a ghost after death | expected | — | done | — | `P/Entities/Mobs/Player/observer.yml` | No follow-lock |
| U29 | Crates: open, close, drag | expected | Station: cargo | partial | in game `crates` | `Controls.xml` | Crates arrived with cargo's first pass (RE-SS3D/SS3D#1562); crates drag (U7) |
| U30 | Radial verb menu for extra actions | expected | — | done | — | `Controls.xml` (context menu) | SS3D's adaptation of right-click verbs |
| U31 | **Move in zero-g: push off structures, drift, throw to propel** | must | PT1: drag + zero-g | done | — | `Controls.xml` (spacewalks); jetpack in N16 | MVP1 M15: a knockdown over open space recovers into floating; traction and braking near structures; throwing pushes you back. Owner decided 2026-11-18: `must` (Decision 1) |

## Later

Held back, so agents don't start them without the owner: door remote, Captain's antique laser, mindshield; criminal records, forensics; airlock access configurator, airlock plating; cryo, stasis, cloning, surgery, chemistry; emag, radio jammer, implants, reinforcements, lone operative; death acidifier; climbing tables, sleeping, pointing, slipping, hunger, temperature; encryption-key swaps; stack splitting; whistle. Sources: SS14 rows tiered `later` in the extraction.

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

Update a row's **SS3D** column when its work ships, as part of `update-system-docs`. Re-derive the tiers only when the owner changes the target round. Add a row only with an SS14 source or an owner decision.
