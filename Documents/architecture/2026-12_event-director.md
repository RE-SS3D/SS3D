> Implements: Documents/design/event-director.md (all sections), Documents/design/round-config.md §2 (Station events)
> Touches systems: rounds-lobby, npcs, electricity, atmospherics, gravity, structural-destruction, evacuation, chat-audio-screens, ingame-console
> Status: in-progress

**Progress:** the director is built, tested and on by default. Players liked the director and not its events (2026-12-30), so the events are being reworked in Phase 5; its first batch is built and hand-tested on a host by the owner (2026-12-31). Where Phases 2 and 3 and the design differ, the design is right.

# Event director (Dec 2026)

A director that starts station events by how the round is going. It is built first in shadow mode, where it decides and logs but starts nothing. Then come the seven events whose systems already work. The four that need something new are postponed (Phase 3). All of it is one branch (`feature/event-director`) and one PR (owner, 2026-12-28).

## Starting state (2026-12-28, `b3b38d38a`)

**What the director can read today, on the server:**

| For | Read from |
|---|---|
| Hurt, downed, dead | `HumanHealthController.ServerInstances`, `Snapshot.State` |
| Living crew and their jobs | `EntitySubSystem.SpawnedPlayers`, `RoleSubSystem.TryGetRole` |
| Hostile creatures | `SceneRegistry<NpcActor>.All`, `NpcProfile.Temperament` |
| Bad air or fire where someone stands | `AirHazard.TileIsDangerous`, one tile per person |
| Rooms without power | `AreaSubSystem.GetAllAreas`, `IsAreaEquipmentPowered`, `AreaRecord.ParentTag` |
| Armed nuke, failing engine | `Nuke.State.Armed`, `SupermatterCrystal.Status`, both in `SceneRegistry` |
| Shuttle, round clock | `EvacuationSubSystem.Phase`; `RoundSubSystem.CurrentTimerSeconds`, `Holds.ClockHeld` |

**What each of the seven events already has, and what it lacks:**

| Event | Exists | Missing |
|---|---|---|
| Breaker trip | `ApcController` has a main breaker, synced and on its panel | A way to trip it from `Systems`: the controller is in the UI assembly |
| Burst pipe | `PipeFaults.Rupture`: tears the pipe and the floor over it, syncs, sounds, and is welded shut by `PipeRepair` | A public pick of a pipe in a room (`CanRupture` is private) |
| Gas leak | The same tear, its gas jet, and a welder flame that lights plasma | A tear that pours out a limited gas of its own. No room has a plasma pipe, and plasma put in the supply line would reach every vent |
| Space dust | `TryApplyStructuralDamage` breaks a window or wall from outside; both can be repaired | Choosing where it hits |
| Gravity outage | `GravityGenerator.ServerSetBreaker`; the panel resets it | Nothing |
| Carp migration | `NpcSubSystem.ServerSpawn`, carp that see and bite through windows | A reason to come. A creature with nobody within 24 m sleeps, so a school spawned in space would hang there |
| Vent infestation | Rats and hostile rats in `NpcCatalog` | Choosing a vent |

**Firststation**, the map to build for, has 61 rooms with an APC each, 73 vents, 435 supply and 450 waste pipes, 129 steel windows (96 of them reinforced), one gravity generator, one supermatter, a cargo console and a communications console.

**Limits to respect:** folder cycles in `Systems/` are at their ratchet (50 of 50), and settings other than the server's name, message and OOC mute are lost on a restart.

## Decisions

1. **`DirectorSubSystem` is a plain server service**, like `NpcSubSystem`: `EnsureSubSystem` in `SystemsBootstrap`, no hub prefab edit, nothing synced. It steps once a second on its own `SimulationClock` channel, which a world suspension pauses, and skips the step while `RoundHolds.ClockHeld`.
2. **`Systems/Director/` is a leaf.** It uses the other systems and only the console, the lobby and the bootstrap use it. So the storyteller and settings enums live in `Rounds/`, and no gameplay system ever calls the director.
3. **The rules are plain C#, fed by one struct.** `StationSense` fills a `StationReading` each step. `Tension`, `DirectorWave`, `JobDemand` and `EventPicker` take readings, times and a seeded random, and touch no scene. All tuning numbers sit in one file, `DirectorTuning`.
4. **Secrets can't leak, by what the reading holds.** `StationReading` has no field for an antagonist or the mode. "Crew" means whoever is on the public crew manifest, so a nuclear squad counts for nothing and a future traitor counts as the job they hold.
5. **An event is one class, found by type** (as `InspectorKinds.All`): a new event is a new file and nothing edited. `IStationEvent` has two halves:
   - *Describe:* id, size, main job, jobs served, weight, cap and gap, the system it occupies, its announcement, `WhyNot` (a cheap check that says in words why not), `CanAct` (false until Phase 2 builds the other half), and `TryPlan`, which picks a real target or says why there is none.
   - *Act:* `Start(plan)` and `IsOver(plan)`.
6. **Phase 1 writes the *describe* half of all seven**, so shadow mode finds real targets on real maps. Phase 2 writes the *act* half.
7. **Shadow mode pretends.** An event that never starts raises no tension, so a wave would never peak. In shadow, a picked event adds its nominal tension for its nominal length and occupies its system for that time. Those log lines are marked. Shadow mode can therefore tune picks, gaps, targets and who gets work; how hard a peak lands can only be tuned with events on.
8. **An event occupies its system until it is over** (breaker on, pipe welded, creatures dead or gone), at most 10 minutes. An ignored fault stays broken after that, but no longer blocks others of its kind.
9. **Two clocks, one wave.** `DirectorWave` goes Settling in → Build-up → Peak → Recovery → Build-up, with Holding (the crew is losing), Shuttle called (small events only) and Stopped on top. A recall re-enters at Recovery. The last five minutes of the round timer count as Shuttle called.
10. **Settings:** director on (the default), shadow or off; storyteller, with a line or two under the choice saying how the selected one behaves; how often; largest size; a list of disabled event ids. They apply at once in any round state, since §7 of the design switches storyteller mid-round, and are saved beside the OOC mute so that a restart keeps them. The lobby's Server Info tab shows the storyteller, except when the director is off or in shadow. This adds to a struct sent to clients, so the commit has `Protocol-Bump: yes`.
11. **Admins use a console command first**, `director`: `status`, `log`, `pause`, `resume`, `cancel`, `start <event>`, `storyteller <name>`, `watch`. Its actions go through `AdminActionLog`. A chosen event waits 30 seconds before it starts, and `cancel` stops it. Only admins who typed `watch` are told what is coming, because an admin who plays would otherwise have every event spoiled.
12. **The log is one structured line per decision** (`DirectorPick`, `DirectorPhase`, `DirectorEventOver`), with the tension's parts, the pick, and every event passed over with its reason. A line is written when something is picked or the wave changes, plus one tension line a minute.

## Starting numbers

All to be tuned from shadow logs.

| | Central Command | Ian | The Honkmother |
|---|---|---|---|
| Settling in | 5 min | 5 min | 5 min |
| Gap between events in a build-up | 2.5–4 min | 5–7 min | 1–8 min, in any part |
| Longest build-up | 7 min | 10 min | no waves |
| Tension that ends a build-up / a recovery | 60 / 20 | 45 / 15 | — |
| Rest | 4 min, 30 s less each wave, at least 2 | 6 min, never shorter | — |
| Largest | Large, from the second wave | Medium | Large |
| Longest hold | 6 min | 6 min | only at maximum tension |

**Tension, 0 to 100**, is the sum of these, capped; the first three are divided by living crew:

| Part | Weight |
|---|---|
| Critical, or dead (fading over 5 min) | 100 each |
| Downed | 60 each |
| In dangerous air | 50 each |
| Hostile creature within 12 m of crew | 8 each, at most 40 |
| Departments with an unpowered room | 5 each, at most 25 |
| Armed nuke, or supermatter at Danger or worse | 100 |

## Phases

### Phase 1: The director, in shadow mode

- [x] `Rounds/`: the enums, the settings fields, saving them, applying them at once, and the public storyteller name.
- [x] `Director/` rules with EditMode tests: `Tension`, `DirectorWave`, `Storyteller`, `JobDemand`, `EventPicker`, `DirectorTuning`.
- [x] `StationSense`, `DirectorSubSystem`, the event list, and the *describe* half of the seven events.
- [x] The log and the `director` command. `start` refuses until an event can act.
- [x] The lobby: a **Station events** section in Server Settings (director, storyteller with its explanation, how often, largest size, events), a **Storyteller** row in Server Info.
- [x] The default stays shadow on the branch until Phase 2 works, then becomes on (2026-12-30). A server that saved its settings while the default was shadow keeps shadow.
- [x] Run a full round on Firststation in shadow and read the log: every event finds a target there, or says why not.

**Where the build differs from the lines above** (2026-12-28):

- *Sizes are events of their own.* The larger carp school and the hostile rats are `carp-migration-large` and `vent-infestation-hostile`. They share a **family** with the smaller one: the cap, the gap and the switch in the server settings count per family.
- *A build-up that tension ends gets no more events.* The station made that peak itself, so adding to it would be piling on.
- *Holding starts at tension 80, 65 and 100* for the three storytellers, above the 60 and 45 that make a peak. When a hold runs out with the station still in trouble, only small events come until tension drops.
- *Rats and carp are separate systems* (`Vents` and `Space`). As one system, the rats that nearly every build-up brings kept the large school away for good; the first simulated rounds showed it.
- *The main engine is off limits.* No event picks a pipe or a breaker within 15 tiles of the crystal or in the gravity generator's room, and nothing lands within 8 tiles of the crystal, the nuke or the evac dock.
- *An event that fails to find a target* rests for 2 minutes, and another is tried a second later.
- *A department counts as unpowered* only through a room that has both an APC and a department, so Arrivals and the Treatment Room don't count.

**Done when** a round's log reads like the design's worked example, with nothing on the station changed by it.

### Phase 1b: Server Settings, redrawn

The owner found the form too long with the events in it (2026-12-28), and approved a redraw in the [UI bible](../plans/assets/ui-bible/index.html) (`#lobby/server settings` and the `server: …` states). It goes in this PR as a commit of its own.

- [x] Draw it: a round strip that stays on top, and Round, Events and Server sub-tabs in the player Settings' rows.
- [x] Port it: `LobbyServerSettingsView` keeps the strip and the sub-tabs, with a view per sub-tab (`LobbyRoundSettings`, `LobbyEventSettings`, `LobbyServerGeneralSettings`) on the player Settings' style sheet. Element names stay, and hidden sub-tabs stay built, because `LobbyLifecyclePilot` looks elements up by name. A typed number is kept within its limits. Two differences from the drawing: a row in a half-width column gives its name less room, so the control doesn't wrap, and the picked card's text is at full strength.
- [x] **Random**, a fourth storyteller (owner, 2026-12-28): a new `Storyteller` value, appended. The server draws one of the three at round start (`DirectorRun.Teller`) and keeps it for the round, whatever else is changed; picking Random during a round draws then. Proposed, not yet confirmed by the owner: equal chances, Server Info says only "Random", and `director status` shows admins the one drawn.

### Phase 2: The seven events

The owner tried each one by hand on Firststation with `director start <event>` (2026-12-30): they work well, and being mostly subtle is right.

- [x] **The machinery.** `IStationEvent.Start` and `IsOver`; an event that can't start after its warning is dropped with the reason. Plans that must remember more than a tile (the pipe, the creatures) are subclasses of `EventPlan`.
- [x] **Gravity outage.** Turns the breaker off and announces it then. The generator takes 100 s to run down, so a quick Engineer saves the gravity.
- [x] **Breaker trip.** `IApcMainBreaker` in `Electricity/`, implemented by `ApcController`. Trips with a crackle of sparks. An APC's panel needs Engineering access, so it is only picked while someone alive has a job that opens it.
- [x] **Burst pipe.** Only a pipe whose line is at least 50 kPa above or below its room. Measured on Firststation (2026-12-28): supply and waste are one line each, about 440 pipes. The waste line is near vacuum, and a tear draws a 30-tile room from 101 to 85 kPa in 90 s. The supply line settles near the room's own pressure, so a tear there does nothing and starves no vent. In practice every burst is a waste pipe.
- [x] **Gas leak.** `PipeFaults.RuptureWithCharge`: the tear pours out a charge of its own over 2 minutes, from `MatterAccount.Supply`, while the line keeps its gas. The charge is 10 % of the air in the room, counted up to 60 tiles. Once empty it is an ordinary torn pipe. Welding it stops it. Plasma or CO₂, at random.
- [x] **Space dust.** Breaks the window or wall `DustLine` found: the glass leaves its frame, a wall its girder, and both let the air out. Over once the tile is airtight again.
- [x] **Vent infestation.** 3–5 rats, or 2–3 hostile ones as the medium version, at a vent nobody can see, preferring Service and Maintenance. Dropped when someone walks into view during the warning.
- [x] **Carp migration.** `NpcBrain.Migrate`: swim to a point outside a window near people, awake the whole way, then live as any carp. It gives up after 2 minutes, and ends early if it sees someone. The school appears 8–10 tiles off the map's edge, at most 60 from its window, one carp per 3 crew: 2–4, or 5–8 as the large version, within the cap of 30 hostiles. A school of 5 took 25 s on Firststation.
- [x] **Grid check** (added by the owner, 2026-12-28; it was in the design's second set). `IApcMainBreaker.ServerFailPower`: every APC on the station map cuts out and comes back by itself after 60–240 s, drawn per room as in /tg/. A reset at the panel brings a room back sooner, and one that was off already stays off. The rooms go dark one after another within 3 s: 51 of them in one frame took 54 ms on Firststation. `StationRooms.NeedsItsPower` spares the main engine and the gravity generator, here and in the breaker trip. It is the only event with an `EndAnnouncement`, said once the last room is back.
- [x] **Blown lights** (added by the owner, 2026-12-30). `LightFixtureBulb.ServerBreak` on two to eight lit fixtures of one room, fewer than the ten a new light replacer holds. Over once each has a whole light again. Its own system (`Lights`), so an unlit room doesn't keep breakers from tripping.
- [x] Announcements from Central Command, for the events that have one, each followed by /tg/'s announcer: `granomalies.ogg` for gravity and `aliens.ogg` ("unidentified lifesigns") for carp, where /tg/ itself plays its general `attention.ogg`. The grid check has `poweroff.ogg` and `poweron.ogg`. The others stay silent, hostile rats too (owner, 2026-12-28).
- [ ] A round on Firststation with the director on.

### Phase 3: The four that need something new (postponed)

Not part of this effort (owner, 2026-12-30): inspection and supply request are too complex right now, and the other two wait with them. What that costs: **until they exist, the Chemist, Bartender and Captain get no work from the director, and every recovery is silent,** since only requests are allowed in it.

- **Inspection**: grade dirt, dead lights, unpowered rooms and breaches; pay departments through `EconomySubSystem`.
- **Supply request**: recognise what is on a cargo pad, a deadline, payment, and a list of what the station can make.
- **Scrubber overflow**: a froth liquid that slips, poured with `FloorLiquidTiles.Pour`.
- **Bad batch**: taint on a vendor's stock that food and drink carry into whoever eats them.

### Phase 4: Finish

- [x] A [director](systems/director.md) system map, the INDEX row, slice R7 and row ENG14, and the design doc where the build differed.
- [ ] The full checks below, then the owner's playtest.

### Phase 5: The events, reworked

Every main event gets a cause, a warning and something the crew can do (design §1). In the same PR.

- [x] **Groundwork.** `Lead` (the crew's time to prepare, after the admins' 30 s), `Step`, `RoundChance`, and `IStationFault` for the parts of a larger event. `JobDemand` serves only the main job when an event starts.
- [x] **Meteor shower**, for space dust. `HazardSubSystem` throws the rocks: 2.5 s of flight that every client sees, then the hull tile breaks and a small blast goes off behind it. 4 rocks, or 9 bigger ones.
- [x] **Electrical storm**, for the breaker trip and burst pipe as main events; both stay as rare surprises. A runaway pump can't reach a pipe's 9,000 kPa rating: it stalls 450 kPa above its inlet, and Firststation's main line would take about 800,000 mol. So it hammers one pipe within 6 tiles (`PipeFaults.Hammer`), which strains and creaks as an overpressured one does.
- [x] **Gas leak** removed, with `PipeFaults.RuptureWithCharge`.
- [x] **Ion storm, AI malfunction, AI connection lost** (2027-01-02, with the station AI's own PR): `StationAiEvent` and its three kinds.
- [ ] Vendor recall. Check first whether food or drink from a vendor can carry a reagent.
- [ ] Toilet overflow. SS3D-Art has `Toilet.blend` and `Plunger.blend`; neither is imported, and no map has a toilet.
- [ ] Solar flare (then the grid check goes), rats (scratching, dirt), heart attack.
- [ ] Radiation storm. Radiation is built: `BodyRadiation.ServerIrradiate` works per body, so a storm can go by room.
- [x] **Blown lights** only as a fault of the storm, no longer an event (owner, 2026-12-30).

Left out (owner, 2026-12-30): the supply request and the stray supply pod, too complex for now. The gravity outage stays as it is: its announcement is enough.

## Owner answers (2026-12-28)

- **A breaker trip darkens one room**, chosen among the rooms people work in. Stations aren't big enough yet for a whole department.
- **The director is on by default** when the PR merges, and is a server setting from Phase 1. The storyteller is picked beside it, with a brief explanation of each. Shadow stays as a third choice, for tuning.

## Risks

- **Carp may never get in.** They only break windows and doors, and need a window with people behind it. If a school often gives up outside, let it aim for a window of any occupied room and stay longer. The owner's hand test (2026-12-28): the event works, but parts of the station have few windows, so carp there don't see anyone. Taken as a mapping matter, not a change to the event.
- **Most work goes to the Engineer:** the main job of five of the seven events. Favouring whoever waited longest can't help jobs that no event serves, so the shadow log should count work per job.
- **Small crews have few choices.** With 3–5 players, many events lose their main job. The log's reasons show whether anything is left to pick.
- **Server cost.** One step a second over people and 61 rooms is small. Choosing a target scans pipes or the hull, so only a picked event plans. If it finds no target, that is logged and the next one tries a step later.

## Tests

- **EditMode**, for the rules: tension from made-up readings, the death fade, each wave change, hold limits, shuttle and recall, small crews, the picker's reasons one by one, the longest wait winning, disabled events, storytellers. Every event has a unique id and a main job that exists. `StationReading` names no antagonist or mode. `DustLine`, a charged pipe tear with its gas accounted for, and the migrating brain.
- **PlayMode:** one new fixture, `StationEventScenarios`, on Firststation: each event finds a target, does its one thing, and counts as over once repaired. It guards that events still fit the shipped map as map and systems change, which no EditMode test can. The existing `CarpScenarios`, `NpcRatScenarios` and `PipeWrenchScenarios` run too.
- **Remote client, by hand:** a second client sees the gas jet, the dark room, the carp and the banner. Everything travels in state that is already synced.
- **Two rounds in a row:** nothing of the first round's director is left in the second.
