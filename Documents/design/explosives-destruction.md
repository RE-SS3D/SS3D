# Explosives & structural destruction — design document

> Status: active

Defines how structure takes damage and breaks, and how blasts travel. It also closes a loop chemistry deliberately left open — its own bad-mix explosions were scoped as "a lightweight, local, container-centered effect... not a redesign of blast mechanics generally" (`chemistry.md` §6, §13), on the assumption a real system would exist elsewhere. This is that system. Builds on shuttles' hull-breach-into-atmosphere pattern (`shuttles.md` §6), electricity's local-fault-into-hazard pattern (`electricity.md` §6) and health's per-limb brute damage (`health.md` §2).

## 1. Design philosophy

The native-vs-leftover test, aimed at explosions: SS13's blast resolution is concentric rings drawn from an epicenter — devastation, heavy, light — indifferent to whether a wall stands in the way. That's a BYOND-grid simplification, not a model of how overpressure actually behaves. A real blast wave travels preferentially through open space and gets stopped by intact structure. SS3D already has the real data to resolve that properly — a tile-adjacency graph, not an invented one.

Three decisions fall out of that:

- **Propagation follows connectivity, not raw distance.** A blast travels tile-to-tile through open space, blocked by intact walls and closed doors, falling off per hop — not a radius that ignores geometry.
- **Structural failure is diegetic warning before catastrophe**, not a silent HP counter that's fine until it's gone. A wall under attack looks progressively wronger before it opens, the same tiered-visibility convention wound severity already established for bodies (`health.md` §5).
- **One damage model, many sources.** A blast doesn't care whether it started as a thrown grenade, a chemistry bad-mix, an electrical overload, or a shuttle impact — all of them terminate in the same event this doc defines. Weapons feed the same structural damage too, after the material's resistance: gunshots and energy bolts wear down a wall far more slowly than a charge, and hand weapons break windows, tables and furniture but don't dent a steel wall or an airlock. As in /tg/, getting through a wall without explosives is an engineer's job with tools, not a fight with a crowbar. A breach that results is not a special case either — it's the same atmosphere-connects event chemistry's gas hazard and a shuttle's hull breach already are.

## 2. Blast resolution — propagation

An explosive event is: an epicenter tile, a yield (starting force), and a falloff rate.

**A blast spreads outward from the epicenter tile by tile**, spending force as it goes. Each step into an adjacent open tile costs force per the falloff rate; a closed door or intact wall blocks that path outright, the same physical-blocking rule occlusion, atmosphere and light already share. There's no artificial radius — a blast ends naturally once its remaining force is too small to do anything.

**Overpressure needs air to carry it.** A blast stops at vacuum: set off a charge in space, or in a room that has already vented, and the shock wave has nothing to travel through. That makes a vented section genuinely safer from a second blast, and it's a real decision for an attacker.

**What force does on arrival at a tile:**
- A structural object present (wall, door, window) takes structural damage per §3.
- The floor of that tile takes damage per §3 (Floors). Force left over once the floor tile, or the door, window or wall standing in its place, is gone reaches the pipes and cables under it. A girder is too open to cover them; an empty window frame left standing does. Pumps, valves and pipes on top of the floor take the blast directly. An open firelock goes with the doorway: once the floor or door over it is destroyed it takes the blast as a shut one does.
- Furniture and machines on that tile take damage per §3 (Furniture and machines).
- A character present takes brute damage per §5.
- Loose items on that tile are destroyed by a strong blast (§3, Loose items).
- Nothing present: the hop simply continues outward until force runs out.

**Cascading breaches happen for free, not as a special case.** If a door or thin wall crosses its own Destroyed threshold (§3) mid-resolution, that edge opens and the same in-progress traversal can continue through it — the blast punching a second hole doesn't need separate sequencing, it's the same pass reading updated state.

## 3. Structural failure — multi-stage, per tile

Damage accumulates **per structural tile**, not room-wide. This is a deliberate departure from the shuttle doc's per-Area hull integrity (`shuttles.md` §6) — a ship-scale pool was the right grain there; here the entire point is that *this specific wall* tears open while its neighbor doesn't, so the grain has to be the wall itself.

| Stage | What it looks like | Effect |
|---|---|---|
| Intact | Normal | Full integrity |
| Damaged | Visible dent or scorch | Cosmetic only — the first real warning something hit it |
| Cracked | Visible crack, audible hiss, a vapor/particle wisp | The last warning. The wall no longer seals perfectly, but the rooms on either side stay separate — no room-to-room leak until it's Destroyed |
| Destroyed | The tile's wall object is removed from the world; becomes a standing girder or an open tile, with a little salvage (`construction.md` §8) | Full breach: atmosphere connects fully (§4 below) |

**A big blast comes apart over about two seconds** (2026-12-08). Everything is decided the moment it goes off: which walls are Destroyed, who is hurt and thrown. Taking the broken walls away then runs nearest the blast first, as a wave across the station, while a breaching charge still clears at once. A Destroyed wall still standing shows its cracks until it goes, and the walls right beside a body the blast throws go before it flies. /tg/'s explosion subsystem spreads a big blast over several ticks in the same way.

**Repair returns a damaged wall straight to Intact** — one ordinary repair with a welder, not a walk back through every stage. A Destroyed wall is rebuilt, not repaired. No explosion-specific repair tool. Rebuilding is `construction.md` §6 and §7.

**Windows on dual-grid maps break in two parts** (owner, 2026-12-05). The glass and the frame each have their own integrity. A shot or a melee hit damages the part it lands on: the pane, or the sill and posts. A blast damages both. Breaking the glass leaves the empty frame, which blocks movement but lets air through, so the room vents (§4), and drops shattered glass (shards, plus steel rods for reinforced glass). Breaking the empty frame clears the tile and drops degraded steel salvage; breaking a glazed or classic window whole drops both glass and frame salvage, while a frameless glass panel drops shards and its grille separately drops steel rods. In /tg/ a window and its grille are separate targets in the same way. Classic windows still break whole. Rebuilding is `construction.md` §7 and §9.

**Structural salvage & /tg/-style wall breakup.** Everything a destroyed structure leaves behind is an actual structure or an item you can pick up, never loose rubble. Non-devastating hits (weapons or moderate blasts where hull plating survives) strip steel walls and plated girders down to a standing girder (blocking movement while letting air and sight through) and drop the degraded plating (one steel sheet, or one reinforced steel sheet for reinforced walls); devastating blasts (at or above 1.5x max integrity, such as a breaching charge or bomb epicenter) obliterate wall girders too and vaporize salvage drops at the epicenter instead of carpeting the breach in sheets and debris. Non-blast destruction (melee, ranged, console) of girders, window frames, doors, firelocks, grilles, machine frames, and constructible machines drops full degraded salvage derived from their construction materials (half clean dismantling yield rounded down, minimum one, with glass sheets shattering into shards, and violent machine destruction losing delicate electronics/circuit boards while keeping structural steel, cable, and glass shards). Moderate blasts below the 1.5x devastating threshold stay bounded to a single primary salvage item per destroyed structure (and drop nothing if the blast also breaches the hull plating beneath that tile) so large explosions stay clean and do not spam dozens of item entities.

**Floors.** Every tile has a floor, and blasts damage it. The station is a single plane (`vision.md` §3), so a hole in the floor opens to space, never to a deck below. A floor has two layers:

| Layer | What it is | Air | When destroyed |
|---|---|---|---|
| Floor tile | The walkable surface | Not a seal: prying a tile up to reach the wiring never vents the room | Knocked loose, leaving bare plating. Non-blast floor destruction drops the matching loose floor tile item when plating survives (non-pryable dirt, grass, reinforced, and plating-look turfs drop nothing); blasts strip floor tiles straight to bare plating without dropping loose floor tiles (matching /tg/station and preventing rooms from being carpeted in tile entities) |
| Plating | The hull, with the tile's pipes and cables in it | Airtight | A hole to space: the room vents through it, and the pipes and cables in that tile are destroyed |

A blast knocks floor tiles loose over a wider area than it breaches plating; only a strong blast, close to its epicenter, punches through the hull. Exposed plating shows its pipes and cables, which can be damaged on their own (`electricity.md` §6). Re-laying a floor tile is cosmetic. A hull hole is sealed by laying plating over it from metal sheets — a single placement (`construction.md` §4), not the construction ladder — after which the room can be repressurized (`atmospherics.md`).

**Furniture and machines.** Furniture and machines take damage from blasts and heavy hits and break: a broken object stops working and leaves debris (a smashed table, a dead APC, a burst canister or ruptured liquid tank — whose contents then follow their own system's rules). A blast about twice as strong as it takes to break a machine leaves no wreck at all, and lights, alarms and other wall fittings are blown off walls that stay standing (owner, 2026-12-23: everything not marked indestructible can be destroyed). Constructible furniture (tables, metal chairs, booths, lockers) drops degraded salvage derived from its construction materials — half the clean dismantling yield rounded down (minimum one), with glass sheets shattering into glass shards — unless a blast also breaches the hull plating beneath it; decorative plants and plastic chairs drop no salvage beyond any stored contents. Overpressurized handheld gas tanks (`atmospherics.md` §6) and ignited welding fuel tanks (`cleaning.md` §2) feed the same §2 blast resolution scaled by overpressure or remaining fuel quantity, and secondary detonations triggered inside a blast queue sequentially so chain reactions never recurse or duplicate. They don't get a wall's staged warnings; they hold no air, so there is no breach to warn about. A vending machine's glass is the one thing that goes first. A broken machine or piece of furniture is built again rather than repaired (`construction.md` §9a, §9b). The four vendors that show their goods hold twice what other furniture does (32 integrity, not 16), so their glass breaks well before they are wrecked and there are hits left to shake the goods out (`economy.md` §5). The nuclear device and the supermatter crystal are exceptions: no blast destroys either, or the plating it stands on. A delaminating crystal still destroys itself, hull and all.

**Loose items** (owner, 2026-12-23: scanners, medkits, tanks and toolboxes lay untouched after a Syndicate bomb). An item lying in the open where the force is 100 or more, /tg/'s heavy blast, is destroyed with everything in it; so is whatever a locker or machine held when such a blast destroyed it. Below that, items survive. Salvage, debris and what a burst body drops are left, as is a charge that is already armed and anything that must stay on the station: the nuke disk lies where it was after any blast.

## 4. Area & atmosphere consequences

**A breach never changes areas.** A blown wall connects the air of two rooms, not their departments: each side keeps its area, its APC, its access and its cameras (`area.md` §3). A passable hole is not a department merger — security's armory stays security's armory even when there's a hole in its wall.

Atmosphere connects or leaks exactly as any other breach already does — chemistry's gas hazard (§5 there) and a shuttle's hull breach (`shuttles.md` §6) both already established this same decoupled-but-adjacent relationship; a station wall breaching from an explosive is not a new atmospherics-adjacent mechanic, it's the same one firing again.

A hull hole in a floor is the same: the tile keeps its area, and the room vents to space.

What a breach *does* change is physical: air rushes through, people and loose items can pass, and the hole is a route. The station's map of rooms doesn't move.

## 5. Damage to crew

Force reaching an occupied tile applies **brute damage through the existing per-limb model** (`health.md` §2) — a blast is a physical impact, not a new damage type. It hits the whole body at once (owner, 2026-12-29): the force is shared out over all seven zones, the chest taking the most, then the groin and legs, then the head and arms, and each zone's armor absorbs the same share of what it would of a hit there, so armor takes no more off a blast than off any other hit. The shares add up to the force, so a blast does no more in all than its force says. A limb that is gone takes nothing, and its share is lost. /tg/ spreads an explosion's damage over the body too (`take_overall_damage` in the human `ex_act`). Severity scales with however much force is left when it reaches that character — the same falloff figure §2's traversal already computed, not a second calculation. Close to the epicenter it also knocks the character down (`combat.md` §5). Blast damage is a hit, so armor absorbs it (`armor.md` §2).

**Close enough, it bursts the body** (owner, 2026-12-29): a person whose tile takes force **130** or more is gibbed (`health.md` §4), alive or dead. With today's yields that is on a C4 or on the four tiles beside it, on an X4 or any of the eight tiles round it (further where its cone points), within about 15 tiles of a Syndicate bomb in the open, and never from a minibomb. **Bomb armor can save them** (`armor.md` §2): only the force that gets past it counts, so a suit that would not stop a Syndicate bomb still saves its wearer from a C4. This is /tg/'s rule, where a devastating explosion gibs a human unless their bomb armor is high enough. /tg/ asks for a fixed amount of it, which hardly anything but a bomb suit has. SS3D has no bomb suit and a force that falls off by the tile, so every bit of bomb armor brings the bursting distance in instead. What the body wore falls loose, as in any gib.

Creatures take the same force as brute and burst at 100 or more (`npcs.md` §6).

**Secondary effects aren't a bespoke explosion-only system** — they're this doc's event re-triggering other systems' existing hazard resolution. Atmosphere ignited by the blast is fire's job (`atmospherics.md` §5), not this doc's; a chemistry storage caught in the radius runs its own bad-mix resolution (`chemistry.md` §6) if the force crosses its container. Recursion, not duplication.

## 6. Explosive items

A dedicated item class, since this is designed here rather than left purely emergent:

- **Grenade** — a thrown item with a fuse timer, detonating on expiry or on impact. Reuses whatever general throwable-item interaction already exists; this doc only defines what happens once it goes off.
- **Breaching charge** — placed against a wall or door tile by using it on that tile, sticks to the structural surface, detonates on timer or remote trigger. Yield is tuned to reliably push its target tile through Cracked/venting into Destroyed rather than being a generalized area-damage weapon — its job is opening a route, not clearing a room.
- **Timed charge** — freely placed anywhere, not wall-locked. Arm, visible countdown, defuse with wirecutters. Defusing is a real interaction against a countdown a player can see and act on in time — a tool check, not a hidden roll or a minigame — the same "info is legible, skill is real-time" principle the hacking interface already runs.
- **Syndicate bomb** — the operatives' area weapon, sized to take out a department and open the hull around it. It is too heavy to lift: it is dragged into place, armed on a timer the operative sets (90 seconds to 10 minutes) and bolted to the floor, and once armed the bolts can't be undone. It beeps faster as it runs down. The crew defuses it by unscrewing its wiring panel and cutting the wires, which takes long enough that it has to be found early.
- **Remote detonator** — a paired trigger arming a charge for detonation on signal instead of timer. Pairing should reuse comms' existing channel/frequency concept if that extends to short-range device signaling, rather than inventing a parallel radio system — flagged as an implementation-side check, not a fork worth blocking this doc on.

All of them terminate in the identical §2 resolution — different epicenter, yield, and trigger condition, no per-item damage logic.

## 7. HUD touchpoints

No new permanent chrome.

- **Armed charges show their state on the object itself** — a visible countdown or blink, the object as the readout, the same discipline crafting's partial-construction state and armor's wear already follow.
- **Structural damage stages render on the wall model itself** — crack, scorch, hiss and vapor — no HUD overlay, the same "let the world carry the information" rule darkness already established in the lighting doc.
- **One new alert-stack entry**: a proximity warning if a character is within a charge's blast radius as it arms or nears zero, following the existing hidden-until-relevant pattern (`armor.md` §6 set this precedent).
- **This is what already feeds lighting's Effect tier.** "Explosions" is already listed there as a hazard light source alongside fire and hull-breach arcs (`rendering-lighting.md` §3) — this doc's detonation event is exactly what should trigger that Effect-tier light; no new lighting hook needed, just the confirmation that this is the thing it was always meant to plug into.

## 8. Worked examples

**A — Breaching charge opens a sealed room:**

| Step | What happens | System state |
|---|---|---|
| 1 | Charge placed on a wall tile, armed | Countdown visible on the object |
| 2 | Timer expires | §2 resolution runs, epicenter at that wall tile |
| 3 | Charge's tuned yield crosses the wall's Destroyed threshold in one hit | Wall tile removed, girder and all; salvage at the epicenter is vaporized |
| 4 | The hole opens | Atmosphere connects; both rooms keep their own area, power, cameras and access |

**B — Grenade in a corridor:**

| Step | What happens | System state |
|---|---|---|
| 1 | Grenade detonates mid-corridor | BFS spreads down the corridor in both directions and around one corner |
| 2 | Force falls off per hop | Crew near the epicenter take heavy brute damage; crew around the corner take little or none, having cost more hops to reach |
| 3 | A thin interior wall alongside the corridor absorbs partial force | Crosses into Cracked, not Destroyed — hissing and visibly failing, but still holding |

**C — Timed charge, defused:**

| Step | What happens | System state |
|---|---|---|
| 1 | Charge armed, countdown visible | Ticking down |
| 2 | An engineer spots it and applies the defuse interaction in time | §2 never runs — no detonation, no resolution pass at all |

**D — Chemistry's deferred bad-mix, closed:**

| Step | What happens | System state |
|---|---|---|
| 1 | A bad chemical mix resolves as an explosive consequence (`chemistry.md` §6) | Instead of a bespoke local effect, it now calls this doc's §2 resolution directly, epicenter at the container's tile, a small yield |
| 2 | Chemistry's "assumes a lightweight effect exists elsewhere" note is resolved | It was deferring to this doc all along |

**E — A Syndicate bomb in a corridor:**

| Step | What happens | System state |
|---|---|---|
| 1 | Operatives drag a bomb into the corridor, arm it and bolt it down; nobody defuses it in time | §2 resolution runs, epicenter at that tile. A lone breaching charge only cracks sound hull (owner, 2026-11-06), so this takes the bomb |
| 2 | Walls and floor tiles around it go; the plating near the epicenter breaks | A wide hull hole: the corridor vents to space; the cables in it are cut and the room beyond goes dark |
| 3 | Tables and vending machines nearby break | Salvage at best; the machines are gone |
| 4 | An engineer in a suit lays plating over the hole tile by tile and lays new cable | The hull is sealed; the corridor can be repressurized and the lights come back |

## 9. Out of scope for this pass

- Exact numeric values — yields, falloff rates, per-material structural thresholds, defuse timing windows (a balancing pass, not a design decision)
- Ceiling destruction and multi-level exposure — the station is a single plane (`vision.md` §3); a floor hole opens to space, never to a deck below. Worth its own pass only if a multi-level system ever gets designed
- General sustained fire propagation after ignition — this doc and electricity §6 both trigger fire as a consequence, but ongoing spread and duration stay atmospherics' domain (`atmospherics.md` §5)
- Staged damage warnings on furniture and machines, and repairing them once broken
- Staged repair (repair goes straight to Intact)
- Shrapnel as a distinct damage type or projectile simulation — folded into §5's blast brute damage, not a separate mechanic
- Remote-trigger signal/frequency specifics (§6) — assumed to reuse comms' existing model, not detailed here
- Grenade throw arc/mechanics themselves — assumed to reuse whatever general throwable-item interaction exists elsewhere
- Explosive crafting/synthesis recipes — the items exist as designed objects in §6; whether they're player-craftable via chemistry or crafting recipes is a content question, not this doc's

