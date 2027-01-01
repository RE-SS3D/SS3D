# Electricity & power grid — design document

> Status: active

Referenced everywhere as a black box up to now — `area.md` §5 assumes each area has at most one APC, `rendering-lighting.md` assumes an APC that can drop offline and a backup battery that drains, `hacking-interface.md` §6 assumes "the actual power net topology already simulated," `crafting.md` assumes power "drawn from the machine's Area's APC," `shuttles.md` §7 assumes a ship that makes its own power has "an APC in its Area, fed by a generator aboard," `ai-cyborgs.md` assumes a dock station "wired to its Area's APC." This doc is what all of those were pointing at. It doesn't relitigate any of them — it fills in what an APC actually is, what feeds it, and what happens when that feed is cut.

## 1. Design philosophy

Same test as always: is this genuinely good design, or a BYOND-era artifact? Applied here, the answer splits the system in two:

**The physical grid is good design, worth keeping.** A cable network you can trace, cut, short, overload, and repair is real engineering gameplay — sabotage and its detection, redundancy planning, the satisfaction of restoring power to a dark section of the station. This isn't a legacy artifact; it's the same "physical causation over hidden RNG" principle combat and health already committed to, just applied to infrastructure. Cutting power to a room should feel like cutting power to a room, not toggling a flag.

**Per-cable circuit simulation is the artifact.** BYOND-era SS13 models real voltage, resistance, and current across every individual wire tile — a simulation almost no player ever reasons about directly, and one Area has already implicitly ruled out by deriving a device's APC from its physical location rather than requiring it be individually wired (`area.md` §5). What actually matters to a player is answerable with a much simpler question: **is this node connected, through unbroken cable, to a live source — and if so, is that source's total supply enough to cover everyone drawing from it.** That's a connectivity and supply-versus-demand question, not a circuit simulation.

**Three physical tiers fall out of this:**
1. **Generation** — something makes power (§2).
2. **The network** — physical cable moves it around the station, with SMES units as optional big buffers (§3).
3. **The APC** — the local node each Area already assumes exists, the leaf of the tree (§4).

## 2. Generation

**Portable generators and solar.** A **portable generator** is a fuel-burning machine you can wheel into place, bolt down with a wrench (`construction.md` §2) and wire up: load it with fuel sheets, switch it on, and it feeds whatever cable it sits on until the fuel runs out. With solar below, it's the station's baseline and backup source. The supermatter engine described next is the station's main engine.

- **Fuel** is plasma sheets, loaded by hand, up to 50. A sheet lasts six minutes at the lowest power level, as in /tg/. A generator on the map starts with 15, so a slow start doesn't leave the station dark; one built from a frame starts empty. Cargo sells more.
- **Four power levels**, 10 kW each. Twice the power burns twice the fuel.
- **It takes its fuel back out** through the panel's eject button, only while it's off. When the fuel runs out it stops by itself, and a lamp on it warns beforehand.
- **Heat** rises with the level but stays safe at all four. Behind the maintenance hatch sits a power limiter that a multitool takes out in a few seconds: that opens a fifth level, which gets hotter until the generator explodes. Turning it down or off in time saves it, and a multitool puts the limiter back. Anyone who looks at an overheating generator can see it is. /tg/ opens the level with an emag, which SS3D doesn't have yet, so a multitool does it (owner, 2026-12-25).

**Supermatter engine.** A round starts with the station's main engine dark: a **supermatter crystal** sealed in its own chamber in Engineering, as on SS13's stations. The station's batteries hold it for only the first few minutes, as /tg/'s engineering SMES does, with the generators and solar as backup, so starting the crystal and keeping it running is Engineering's job at the start of every shift. That low starting charge is for maps with a supermatter; a map without one starts its batteries fuller, since its crew has no engine to start (owner, 2026-12-23). Three things about it are real, physical and readable:

- **Feeding it.** Emitters fire beams into the crystal and energize it. The more energy it holds, the more it gives off: arcs of electricity that **tesla coils** around the chamber catch and feed into the cable network (§3), plus heat and waste gas into the chamber's air.
- **Cooling it.** The chamber's gas is pumped out through a cooling loop and back in (`atmospherics.md` §6, §8), using the same pumps, filters and pipes as the rest of the station's air. The gas mix in the chamber changes how much power the crystal makes and how hot it runs, so tuning the loop is the skill.
- **Integrity.** A gauge on the chamber's monitor shows the crystal's integrity, and the crystal itself glows and arcs harder as it heats. Too hot, or fed while the loop is broken, and integrity falls; it recovers once the chamber is safe again.

The parts, as on /tg/ (`code/modules/power/supermatter/`, `singularity/emitter.dm`, `tesla/coil.dm`):

- **The crystal** is fixed in place: nothing moves it, and nothing can be built on its tile. It starts inert. Each moment it draws a share of its chamber's air through itself and returns it hotter, with plasma and oxygen added as waste. What that air is made of decides how it behaves (`atmospherics.md` §3): **nitrogen** runs it cool and clean but adds no power of its own, so the emitters must keep feeding it; **carbon dioxide** stops its power draining away; **oxygen** makes the arcs stronger; **plasma** makes it far hotter and dirtier, and so does **steam**, which also weakens the arcs. Too many moles in the chamber, too much power, or exposure to space all wear integrity down too. A chamber that vents is an emergency.
- **Emitters** are machines bolted down with a wrench, fed from their room's APC on the Equipment channel. Switched on, they fire bursts of beams that pass through glass and add energy to the crystal. Anyone standing in a beam is burned like a laser hit. An Engineering ID locks an emitter's switch, and a running emitter can't be unbolted. Any shot that hits the crystal feeds it, and bullets also damage it.
- **Arcs** leap from the crystal more often and harder as its energy rises. A tesla coil in range catches most of them and turns them into steady power on the cable network (§3). An arc with no coil to take it goes to a person, a machine or anything else nearby, and its power is lost. A coil passes most of each arc on, so **grounding rods** near the coils soak up what is left before it finds the engineers, as /tg/'s `grounding_rod` does (owner, 2026-12-13). An arc that hits a person is a shock (§7), and insulated gloves stop it.
- **Touching it is death.** Anyone who touches the crystal, walks or crawls into it, or is dragged or thrown into it turns to ash with everything they carried (`health.md` §4). An item that hits it is consumed. Each one feeds the crystal. Something the station can't lose, such as the nuclear authentication disk, isn't consumed: it turns up somewhere else on the station.
- **The monitor** is a console in the engine's control room. Anyone can read it: integrity, energy, the arc power it gives off, temperature against the crystal's limit, the moles it draws and its waste. Each value opens into what is raising or lowering it, and the gas mix shows what each gas is doing. It needs power, so a blackout darkens it.

**A delamination is a physical consequence, not a percentage roll.** When integrity runs out, the crystal delaminates. Neglect and sabotage both get there, which is why a traitor in Engineering is dangerous. Every lever is a physical object someone can find: plasma in the chamber, a stopped pump or closed valve, a vented chamber, a freezer switched to heat.

- **Warnings, as /tg/ does.** Once integrity starts to fall, the crystal reports it on the Engineering radio channel about once a minute, and when it recovers. Once it nears failure, the warnings move to the common channel. At zero, a 15-second countdown goes out on the common channel, and it stops if integrity climbs back in time. Alarms sound in the engine room as the danger grows.
- **The blast** is a large explosion at the engine (`explosives-destruction.md` §2), larger the hotter the crystal's gas made it run: a plasma-fed delamination wrecks Engineering and its neighbours and breaches the hull, but doesn't destroy the whole station. Nothing is left of the crystal; the station runs on its SMES, generators and solar for the rest of the round.
- **Radiation.** Everyone near the engine at the moment it delaminates is irradiated, whatever walls stand between. A running crystal also gives off radiation all the time, more as its energy rises and much more as integrity falls. Walls, reinforced walls and closed doors stop most of it from a healthy crystal; glass stops less (`health.md` §2 has what it does to a body, `armor.md` §3 what stops it).

**Solar arrays.** A supplemental, zero-risk source. Physical panels that must be aimed at the sun to produce anything — either a manual rotation control or an automated tracker device, both diegetic objects in the world, not a menu toggle. Output follows a real physical cause: station rotation and eclipse periods block the sun on a predictable cycle, so solar output visibly rises and falls rather than sitting at a flat abstracted number. Solar feeds the same cable network as every other source (§3) — no separate "solar grid."

**Not here:** the other SS13 engines (singularity, tesla, thermoelectric generator). The supermatter above is what a station runs by default, as on SS13's current stations; another engine as a map or round-config variant could extend this section later.

## 3. The network — physical distribution

**Cable is a real object.** Use a cable coil on a tile to lay a segment, half a second and one length each; it joins any cable on the neighbouring tiles. The tile needs plating, a catwalk or a lattice with no floor tile over it (/tg/ `cable_coil` `place_turf`). Wirecutters cut it and give the length back. A multitool reads what a run carries: supply (what its generators make plus what its SMES units can put out), demand and stored charge. Map authors place cable in the Map Editor (`creative-mode.md` §4). This is construction and destruction gameplay in the world, not a puzzle on a screen.

**One kind of cable.** As in SS13, there's a single cable type. Generators, SMES units and APCs all connect to the same network; an APC wired straight to a generator works.

**The SMES is an optional buffer.** Physically installed roughly one per department, with its own visible charge gauge and a bigger battery bank than any single APC carries. It charges from the network when there's spare supply and discharges into it when there isn't, carrying a department through a generator outage. A station can run without one; it just has no buffer beyond each APC's own cell. However many rooms hang off it, it gives no more than its output setting at once, as in /tg/. As in /tg/, a mapped SMES comes with five high-capacity megacells (§4), 50 MJ in all, and holds what they add up to. One built from a machine frame runs on the five megacells put into it, charged as they were, and taking an SMES apart drops the cells it holds (`construction.md` §9a). A rapid part exchange device swaps its cells and capacitor for better ones (`construction.md` §9a, "Upgrading a machine"). Its input and output are each set from 0 to 200 kW and start at 50, scaled by its capacitor's grade (/tg/'s 200 kW per capacitor grade), as in /tg/. Its lights follow /tg/'s: the output light is green while it is switched on with charge to give and red while it is off or empty, and the input light blinks yellow while it charges. The gauge is three lamps on its maintenance panel: red from any charge (blinking below 20%), yellow from 40%, green from 80%; the exact charge is on its screen.

**Topology is authored, not fixed.** Cable can run generator-to-APC directly, or through SMES units and in loops to spread capacity and build redundancy — a loop between two or more SMES units and a generator means a single cut doesn't isolate everything downstream, the same redundancy-by-design an engineer would actually build. A single dead-end run is a legitimate authoring choice for a section that doesn't need the redundancy; it's just accepting that a single cut there is a single point of failure. This is a per-section authoring decision, same category as Area's own manual-override authoring (`area.md` §3), not something this doc mandates station-wide.

**Connectivity is live.** Cutting cable splits the network; everything on the side with no live source stops receiving, even if an SMES or APC there still has its own battery reserve to fall back on (§5). Reconnecting — new cable, a splice — restores the flow.

## 4. The APC — local node

The object every other doc already assumes exists (`APC-ENG-03` in the lighting doc's worked example). Physically mounted to a wall within its Area, with two things that open: a **cover** (crowbar) that exposes its cell, and a **wire panel** (screwdriver) that exposes its breaker and wires. Only one is open at a time. The panel's switches are locked: an Engineering ID swiped at the APC or on its screen unlocks them for everyone, and it takes one to lock them again, as in /tg/. The cover has to be shut to swipe the APC itself. Neither the cover nor the wire panel is locked: anyone holding the tool can open it, matching the "physical possession is the gate" precedent already set for every other tool interaction in this project (`surgery.md` §7). Prying the cover takes a couple of seconds and stops if the engineer moves or is hurt, so sabotage has a visible window. A broken APC has its cover knocked off.

**What it shows on the wall** follows /tg/'s APC. The screen plays a green loop with a full cell, blue while the cell charges and red while it doesn't. The light beside it is the lock, red when locked and green when open. The three lights under it are equipment, lighting and environment, left to right: blue when fed on Auto, green when switched on, red when switched off, yellow when a low cell has cut the channel, and dark with the main breaker off. All of it is dark when the panel is: broken, no cell, or a flat cell with no grid.

**The wires**, after /tg/ `code/datums/wires/apc.dm`. Engineers know them by sight; everyone else finds out by trying (`hacking-interface.md` §8).
- **Two power wires.** Cut either and the APC is shorted: it feeds nothing and its cell stops charging until both are whole. A pulse shorts it for two minutes. Cutting one shocks bare hands.
- **Equipment, lighting and environment.** Each cuts its own channel. While the wire is cut the panel's switch for that channel does nothing. Mending puts the channel on Auto, and a pulse flips it. (/tg/ lets the switch override a cut wire.)
- **ID.** A pulse unlocks the panel for anyone for 30 seconds. Cut, the reader is dead and the panel stays locked; mending brings the reader back, still locked. (/tg/ unlocks it on a mend.)
- **A dud.** /tg/'s AI wire waits until something can control an APC from afar.

**Three channels**, each set on the panel to **Off**, **On** or **Auto**, as in /tg/, and separately shed under load:
- **Lighting** — feeds the Key-tier fixtures `rendering-lighting.md` already defines.
- **Equipment** — powers machines, fabricators, and anything else drawing from the Area per `area.md` §5 and `crafting.md` §3.
- **Environment** — atmospherics-adjacent hardware (heaters, coolers, air pumps) — treated here exactly the way Area treats atmospherics generally: a real consumer of this system, not redesigned by it (`area.md` §4).

Auto is where every channel starts, and it gives way to a low cell (below). On holds a channel until the cell is empty, then drops to Off. Two switches sit above the three: the **main breaker**, which cuts them all and stops the cell charging, and **cell charging**, which only stops the charging. As in /tg/, the low-cell cuts follow the cell alone: with charging off, a low cell stays cut even when the grid is back.

**What things draw.** As in /tg/, a light tube takes 160 W and a bulb 80 W, and an airlock 10 W standing still plus 50 J each time it opens or shuts.

**Own internal cell.** Charges from the network when supply exceeds local demand, discharges to cover the gap when it doesn't. This is the literal mechanism behind the lighting doc's existing worked example step 3 ("Backup battery kicks in") — that battery was always the APC's own cell, this doc just names it. Cell capacity is finite and visible on the APC's own gauge, same diegetic-readout rule as the supermatter monitor.

The cell is a real item in a slot behind the cover: an APC starts with an upgraded **megacell**, charged to 90% as in /tg/. It refills from whatever its grid can spare, generator output first and then an SMES's, within that SMES's output rate, and by at most 1% of its capacity a second, so with enough spare power a drained one is full again after 100 seconds. As in /tg/, cells fill in stages: every APC gets to 5%, then 20%, then 35%, before any fills up. **With no cell the APC powers nothing**: lights, equipment and air all drop, and the panel goes dark. A broken APC keeps its cell for anyone to take, but an APC that leaves its wall takes the cell with it. Swapping a cell does not shock.

**Cells and megacells.** As in /tg/, power comes in two sizes of item, with /tg/'s capacities. A **megacell** runs a room: 1 MJ, upgraded 2.5 MJ (what an APC comes with, about 25 minutes of a busy room), and high, super, hyper and bluespace at 10, 20, 30 and 40 MJ. A **cell** is a hundredth of that, 10 kJ up to 400 kJ, meant for handheld gear (§11). An APC's slot takes either, though a standard cell runs a room only for seconds.

Cells and megacells show their remaining charge through a six-state light: blue at 80–100%, green at 60–79%, yellow at 40–59%, orange at 20–39%, red at 1–19%, and black at 0%. This makes a loose or held cell readable without opening a panel. It follows /tg/'s power-store charge light, which uses distinct charge-light states and exposes the store's charge percent ([/tg/ power store](https://codedocs.tgstation13.org/obj/item/stock_parts/power_store.html)).

**Cell charger.** A charger on the Equipment channel fills the cell in its slot at 2.5 kW per capacitor grade from grid power only, never from the APC's own cell: a standard cell in 4 seconds, a bluespace one in under 3 minutes. It takes cells, never megacells, which an APC refills itself. A cell goes in and comes out whether or not the charger has power; it only gains charge while the grid funds it, and the cell stands in plain view on the charger with its leads clipped on. It refuses a cell only while its slot is full or it is broken. (/tg/'s charger refuses a cell while its power is off; here that only got in the way.)

**A machine's screen goes dark without power.** Its panel still opens, but shows nothing and takes no input; only close works. This covers every machine that draws power, the APC (no cell, or a flat cell and no grid) and the SMES (drained, with no generator on its circuit). A canister and a meter need no power, handhelds carry their own, and a wire panel is worked by hand, so those stay usable. A disposal unit's pump stops too, though a load already under pressure still flushes (`disposal.md` §2).

**A low cell cuts channels, as in /tg/.** Below 30% the APC cuts Equipment, below 15% Lighting too, where they are on Auto, and an empty cell cuts everything. Above that a room on its cell runs and looks as it always does. A cut channel comes back 5% past its threshold, so a cell hovering on one doesn't strobe the room. The switches stay where they were set, except that an empty cell leaves an On channel Off, and the readout says what is cut.

**Priority shedding order under insufficient supply:** when what is switched on asks for more kW than can be delivered, Equipment sheds first, Environment second, Lighting last — an engineer with a specific room to keep equipment-heavy can override this per-channel from the panel, but the default protects light before anything else, consistent with darkness already being the load-bearing diegetic signal `rendering-lighting.md` builds its entire Normal/Emergency/Dark model around.

**Wall light switch.** Separately from the APC's breaker, each area has a light switch on the wall that turns its lights on and off by hand (`area.md` §5). It doesn't cut the Lighting channel; it's just the switch by the door.

**Breaker trips are physical events, not hidden rolls.** If total demand across all three channels exceeds what the APC's wiring is rated for, the breaker flips — visible (a spark, a physically toggled switch state) and locally fixable by walking over and resetting it, or remotely diagnosable through the hacking interface's maintenance-mode view (`hacking-interface.md` §3, "full trace to APC/breaker").

## 5. Load & the failure cascade

This section is what actually drives the three-state Area lighting model — `rendering-lighting.md` names Normal/Emergency/Dark and the triggers ("APC power state and backup battery charge") but leaves the causal chain to this doc:

| Cable state | SMES state (if any) | APC state | Area lighting state |
|---|---|---|---|
| Connected, sufficient supply | Charged | Charged, all channels live | Normal |
| Disconnected or insufficient supply, SMES holding | Discharging to cover its branch | Filled from the SMES, all channels live | Normal |
| No supply left | Depleted | Discharging its own cell; Equipment cut below 30% | Normal |
| Still none | Depleted | Cell below 15%: Lighting cut | Emergency: each fixture on its own battery |
| Still none | Depleted | Cell empty: everything cut | Dark once the fixture batteries run down |
| Cable repaired / supply restored | Recharging | Recharging; channels come back past their thresholds | Back to Normal |

The table is the APC left on Auto. Each emergency-capable fixture holds about ten minutes on its own battery and takes ten to refill, as in /tg/.

One thing outside this chain gives the Emergency look too: a turning emergency beacon, with the power still on (`atmospherics.md` §5).

Nothing here is a hidden number ticking down unseen — every row of that chain is visible somewhere physical (a gauge, a lit/unlit fixture, a breaker position), the same "reason about it, don't guess" principle the hacking interface's real schematics and combat's readable accuracy cones already established.

## 6. Sabotage, damage & repair

**Cutting** a cable segment is the simplest sabotage — wirecutters, two seconds, immediately splits the network. The cable has to be uncovered first: pry up the floor tile. Detectable in real time by anyone watching an SMES's charge gauge start dropping or lights going out.

**Blast damage** cuts cables and wrecks devices like any other cut. While a big blast's wreckage is still coming off, about two seconds (`explosives-destruction.md` §3), power holds as it was, then settles on what is left in one step.

**Shorting/overloading** a cable or an SMES by deliberately pushing more demand through it than it's rated for is a more aggressive option — produces a real localized electrical fault (sparks, a small fire) at that node, tying into whatever general fire/hazard propagation atmospherics already handles, same decoupled-but-adjacent relationship shuttle hull breaches already have with atmospherics (`shuttles.md` §6).

**Repair** is ordinary freeform construction — new cable coil, a splice, restoring the graph edge — no special "hacking" tool required, matching the project's running "engineers do maintenance, hackers exploit weaknesses, both use the same physical tools" distinction (`hacking-interface.md` §1).

**Detection trail.** Same principle already established for hacking's security bypass consequences (`hacking-interface.md` §6): a cut cable or a tripped breaker is a real, inspectable event, not something that happens invisibly. Whether it also writes to station logging/cameras is inherited from whatever that infrastructure ends up being — not redesigned here.

## 7. Hazards — electrocution

A live, exposed, or damaged cable (or a device with a compromised ground, e.g. after water contact — reusing whatever wet/conductive interaction already exists for atmospherics/liquids if that's in scope elsewhere) can shock whoever touches it. Reuses the existing per-limb burn damage type wholesale (`health.md` §2) — no new damage pool invented for this. A shock follows /tg/'s `electrocute_act`: sparks, a burn on the touching arm, 8 s on the floor, 20 s of shaking, a 4 s speech stutter, and a stopped heart restarts. Whoever the victim drags or is dragged by takes three quarters of it, and insulated gloves stop all but the sparks. It floors someone longer than a stun baton (`combat.md` §5), which is why wiring is engineers' work.

**Cable shocks bare hands every time it carries power.** A run is live while a generator on it is producing or an SMES on it is switched on with charge. The shock stops a cut before it starts. Laying a length onto a live run shocks too, but the length stays down. /tg/ rolls 50% for each (`cable.dm` `shock(user, 50)`); here it is certain, so gloves or a dead line is a rule you can learn, not luck.

## 8. HUD touchpoints

No new permanent chrome, same discipline as every doc in this project.

- The supermatter monitor, SMES, and APC interaction use machine screens, which replace the HUD while open (`main-hud.md` §4).
- Gauges (heat, charge, output) are physical readouts on the object itself, per §2 and §4 — nothing duplicated into a UI panel. The crystal's own readout is its glow, light and sound, and examining it gives its state in words. The supermatter monitor (§2) is a console with a machine screen, not a HUD panel.
- Being irradiated shows the radiation alert in the existing stack (`main-hud.md` §9).
- A player losing local power gets no special power-specific alert icon; the existing lighting-state transition (`rendering-lighting.md` §4) and any equipment simply failing to respond are the feedback. Consistent with "if the world can carry the information, it should" rather than adding a fourth alert to the existing stack (`main-hud.md` §9).

## 9. Integration notes

| Electricity element | Touches existing / needed system |
|---|---|
| APC, its three channels, its cell | `area.md` §5 (each Area optionally owns one APC) |
| Lighting channel, Normal/Emergency/Dark cascade | `rendering-lighting.md` §4, §11 |
| Equipment channel | `crafting.md` §3 (fabricator power draw), any other Area-resident machine |
| Environment channel | `area.md` §4 (atmospherics, deliberately decoupled but adjacent) |
| Cable as physical object | Laid with cable coil, cut with wirecutters (§3); Map Editor placement (`creative-mode.md` §4) |
| Backbone/APC network diagram | `hacking-interface.md` §3, §6 (network panel reads real topology) |
| Electrocution | `health.md` §2 (per-limb burn damage, reused not redesigned) |
| Shuttle power | `shuttles.md` §7 (most shuttles need no power; a ship that makes its own is a small-scale instance of §2 and §4 here) |
| Borg recharge dock | `ai-cyborgs.md` (dock wired to its Area's APC) |
| Supermatter cooling loop | `atmospherics.md` §6 (heat-exchange pipes, thermomachine) |
| Supermatter blast and radiation | `explosives-destruction.md` §2; `health.md` §2 (irradiation); `armor.md` §3 (radiation suit) |
| Touching the crystal | `health.md` §4 (turned to ash) |

## 10. Worked examples

**A — Cascading blackout and recovery (extends the lighting doc's own worked example with the causal chain behind it):**

| Step | What happens | Grid state |
|---|---|---|
| 1 | Engineering — main bay, normal round | Generators running, cable loop intact, SMES-ENG charged, APC-ENG-03 charged, all three channels live |
| 2 | A fire damages the cable segment linking Engineering to the generators | Network split; Engineering's side has no live source |
| 3 | SMES-ENG discharges its own battery bank to keep APC-ENG-03 alive | SMES-level buffer covering the gap; APC itself still fully charged |
| 4 | SMES-ENG depletes | APC-ENG-03 starts discharging its own cell — the room looks no different yet |
| 5 | APC-ENG-03's cell runs down | Equipment is cut at 30%, Lighting at 15% and the fixtures turn red on their own batteries, everything at empty — Area enters Dark when those die |
| 6 | An engineer splices new cable across the damaged segment | Network rejoined; SMES-ENG begins recharging from the generators |
| 7 | SMES-ENG recharges enough to feed the branch again | APC-ENG-03 recharges; channels come back as its cell passes 20% and 35%; Area returns to Normal |

**B — Deliberate sabotage and detection:**

| Step | What happens | Grid state |
|---|---|---|
| 1 | A saboteur cuts cable in a maintenance corridor, out of sight | Everything on the far side of that cut loses its source |
| 2 | Nearby crew notice lights failing in the affected department | Same red-then-Dark cascade as example A, no special "sabotage" flag anywhere — it looks exactly like accidental damage would |
| 3 | An engineer follows the dark section back along the cable | Finds the cut segment by walking the run |
| 4 | Engineer walks to the marked location and splices it | Ordinary freeform repair, §6 — no special "anti-sabotage" tool needed, same tools that fix accidental damage fix this |

## 11. Out of scope for this pass

- Other engine types (singularity, tesla, thermoelectric generator) as map or round-config variants of the supermatter
- Supermatter extras from /tg/: the singularity, tesla and cascade delaminations, anomalies, hallucinations, emitter lens disks, stealing a sliver, and the crystal pulling loose objects toward it
- Numbers this doc doesn't state, such as breaker ratings (a balancing pass, not a design decision)
- Station logging/camera integration for the sabotage detection trail in §6 (cross-cutting infra, not designed here)
- A separate SMES input terminal, as /tg/ has, so that generators feed only the SMES and the SMES feeds the station: §3 keeps one shared network
- The rest of /tg/'s APC: the low-power alarm, lights dimming below 30%, EMP, emag, AI takeover and a remote power console
- /tg/'s lighting extras: bulbs already broken at round start, burns from hot bulbs, night shift, red light on a fire alarm
- Power in handheld tools and weapons beyond the stun baton — a small item-economy question, not grid-relevant. Cells and their charger exist (§4), and the stun baton is the first item that runs on one (`combat.md` §5). /tg/'s weapon recharger, cyborg dock and rigged cells come with the rest
- Editor tooling for authoring cable topology — see `creative-mode.md`

