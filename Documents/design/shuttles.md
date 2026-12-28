# Shuttles — design document

> Status: active

Defines shuttles: vessels that dock with the station, carry people and cargo away, and eventually fly under a player's hand. The emergency shuttle that ends a round (`round-end.md` §3) is the first one this project needs; this doc defines the physical shuttle, and round-end defines the call, the countdowns and the point of no return.

## 1. Design philosophy

The native-vs-leftover test, aimed at physics this time instead of UI or lighting: in SS13, a shuttle isn't flying anywhere. It's a block of turfs copy-pasted (or teleported) from a docked template to a destination, sometimes with an animated transit z-level bolted on to fake continuous motion. That's not a design choice — it's the only thing possible when the world is a stack of independent 2D grids with no real geometry between them. Unity doesn't have that constraint. A shuttle can be a real object with a real transform, genuinely translating and colliding through continuous 3D space, the same way zone targeting replaced the click-a-doll workaround once real geometry existed to aim at.

This isn't a novel bet. Space Station 14 — the other major from-scratch remake of SS13, built in a real engine with real physics instead of BYOND — already validated this exact shape: shuttles fly automated routes by default, but a player who takes the helm gets real thrust/heading control, and flying badly has real physical consequences, including hitting the station. SS3D doesn't need to invent this pattern, just build its own version of it, consistent with everything already established here.

Three rules fall out of that, extending the project's recurring threads:

1. **Automated and manual piloting are one mechanism, not two.** Both drive the identical movement/collision resolution; only the source of thrust/heading commands differs — a waypoint-following behavior versus direct player input. This is the same move stamina made treating exertion and oxy debt as one system with two regimes (`stamina.md` §1), not a parallel model.
2. **A crash is a real collision, not a roll.** Impact force follows from real relative velocity and mass at the moment of contact — the same "physical, not RNG" line combat drew for accuracy and health drew for death (`combat.md` §1, `health.md` §1).
3. **A shuttle's interior is Area, not a parallel space.** It doesn't need its own zone/damage/power system — it needs Area's existing model (tiles, power, per-tile data) attached to something that moves, the same "no parallel model" refrain that's run through every doc since the hacking interface (`area.md` §1).

### First pass

**A shuttle is a moving grid from the start** (owner, 2026-12-24): its own tiles, moving smoothly through space as one thing, as in SS14. SS13's way, copying or shifting a block of station tiles, isn't used even for the first shuttle, because nothing built on it would carry over to shuttles that fly. This replaces the thinner first shuttle of 2026-12-23, which only appeared at the dock. What comes in which order:

1. **The emergency shuttle flies itself.** It is seen coming in, docks, takes people aboard, undocks and flies off to CentCom on a set route. Nobody steers it and it can't be hijacked.
2. **The helm** (§5): someone aboard flies it.
3. **Collisions** (§6). Until then a shuttle that runs into something just stops against it, and nothing is damaged.
4. **Shuttles the crew build themselves**, and the other types in §10.

For the first shuttle:

- **Its walls take damage like the station's** — per tile, through the same structural stages (`explosives-destruction.md` §3).
- **Nothing ends a round by destroying the shuttle** in this pass; the round ends when it arrives (`round-end.md` §3).
- **It is the same shuttle throughout.** A hole blown in it at the dock is still there in transit, and so are its air, its doors, its lockers' contents and whoever is lying on the floor. People move, fight and work aboard as they would on the station.
- **It runs on a full APC.** The shuttle carries its own APC with a full cell and no generator (§7): the trip is too short to drain it. /tg/'s shuttles need no power at all (`code/game/area/areas/shuttles.dm`, `requires_power = FALSE`); here the APC stays, so cutting the power aboard works as it does anywhere else.
- **It has ordinary air and no vents.** A breach empties it for good.
- **Its gravity follows the station's** until it gets its own.
- **The hatch shuts and bolts on departure**, powered or not, moving whoever stands in it inside. A hatch that has been destroyed stays open.

A generator aboard, cargo and mining shuttles, the Nuclear Operative shuttle and escape pods are later passes too (§12).

## 2. What a shuttle physically is

A shuttle is a real object — a root transform carrying its own rigidbody and its own local tilemap/Area hierarchy, parented beneath it. Characters standing on a shuttle's floor are physically on that hierarchy, the same way standing on any moving platform in a 3D engine works; there's no data-layer "you are now considered to be at these station coordinates" trick to maintain.

**This resolves the fork Area's own doc left open.** A shuttle's tiles are never grafted into the station's tile-to-area lookup (`area.md` §2) at dock time — that BYOND-style relocation isn't available, and isn't needed, once collision is real. Instead:

- A shuttle's Area(s) exist permanently, in the shuttle's own local space, whether docked or not.
- **Docking is a physical connection between two Areas, not a data merge.** A docking port on the shuttle and a matching port on the station each sit at the edge of an Area. When aligned and clamped, the seam between them behaves exactly like a door between two station Areas already does (`area.md` §3) — a normal, walkable boundary, camera-adjacent, access-gated the normal way. Undock, and that boundary simply closes again; nothing about either Area's own data changes.
- **Camera network compatibility is already fine, unforced.** Area's camera grouping keys off a stable Area id, not a fixed world position (`area.md` §5) — a shuttle's cameras registering under the shuttle's own Area id works whether the shuttle is docked at the station or three kilometers out. No extension needed there, just confirmation that the existing assumption already holds.

## 3. Docking

**Docking ports** are physical objects, one or more per shuttle and per station dock, each with a defined connection point and orientation. A dock resolves when a shuttle's port physically aligns with a station port within a tolerance — reuses the same "concrete, checkable precondition" shape as defib pad placement (`death-cloning-respawn.md` §3) or an armor seal's coverage check (`armor.md` §3), not a hidden roll.

**A docked shuttle sits square with the station**, tile against tile, so the floor runs straight on through the hatch. Close enough to the port, it is drawn into that place smoothly. Away from a dock it can lie at any angle (§5).

**Clamping and sealing is a short, real, interruptible timed action** once alignment holds — cycling the seam mechanically and atmospherically closed, the same kind of short timed action as wrenching or welding. A shuttle that drifts out of tolerance mid-clamp aborts the sequence rather than snapping into a broken half-docked state.

**Autopilot docks the same way a manual pilot would**, executing a scripted approach along its route to the exact same alignment tolerance — docking isn't special-cased for automation; it's the same check either input source has to satisfy.

## 4. Automated piloting

Most shuttles default to this. A route is an authored sequence of waypoints between two or more docks (e.g., station ↔ a fixed rendezvous point). The shuttle follows it, decelerating and aligning into each dock per §3.

**Autopilot never crashes on its own.** The shuttle looks ahead along its route. If something's in the path — another shuttle, debris, a station structure that wasn't there when the route was authored — autopilot holds position and reports the obstruction rather than forcing through. This is a deliberate asymmetry: automated flight is the safe, boring default; taking manual control is what introduces real risk, not a strictly-worse way to get the same automated outcome.

## 5. Manual piloting

**Taking the helm** means physically occupying a helm console and interacting with it — the same "physical presence is the gate" principle already governing tools in crafting and surgery (`surgery.md` §7), not a menu selection from anywhere on the ship. Whether a given shuttle's helm is itself access-gated (a pilot credential required, versus open to any crew) is left as a per-shuttle-type configuration, not a global rule — an emergency shuttle deliberately left open invites exactly the kind of emergent chaos or heroics this genre thrives on; a proper vessel's helm might reasonably require access.

**Control is direct and continuous** — thrust and heading input, not point-and-click "fly to X." This is what makes manual flight meaningfully different from autopilot rather than a fancier way to trigger the same route, and it's what gives crashing a real skill dimension worth the risk of taking control at all.

**A shuttle turns freely, to any heading** (owner, 2026-12-24), as in SS14, where the console shows an orientation and an angular velocity (`Resources/Locale/en-US/shuttles/console.ftl`), thrusters push it along and a gyroscope turns it (`Resources/ServerInfo/Guidebook/Engineering/Shuttlecraft.xml`). It doesn't turn in quarter steps.

**Momentum, bounded rather than fully Newtonian.** Zero-drag, frictionless rotation reads as simulator-grade flight-model work this project isn't scoping into, and would fight the "approachable, station-sim" register everything else here has kept. Recommend real momentum on thrust (so a heavy shuttle genuinely carries speed and a bad approach genuinely overshoots) with a soft velocity cap and mild stabilizing damping — justified in-fiction the same way SS13/14 already justify it, as inertial dampeners doing normal background work, not a special ability. This keeps controls learnable while leaving real, felt consequences for pushing them too hard. Flagged here as a recommendation, not locked.

**Handing control back:** stepping away from the console, or an explicit "engage autopilot" action, returns the shuttle to automated behavior, which recomputes a route from wherever the shuttle currently is. Both states — autopilot and manual — drive the identical underlying movement/collision system per §1; nothing about §6's damage resolution cares which one was in control at the moment of impact.

## 6. Collision & damage

**Hull damage is per tile, exactly like the station's.** A shuttle's walls go through the same Intact → Damaged → Cracked → Destroyed stages as any station wall (`explosives-destruction.md` §3). One structural model for everything with walls, not a second hull-integrity pool for shuttles. Hull walls and windows are as strong as the station's reinforced ones, and crew can't take them apart yet. They never join the station's walls, so a docked ship still reads as a ship.

**Blasts cross only at a docked hatch.** One aboard damages the shuttle, and the station only through the join; one beside a hull without a join damages its own side only.

**Until collisions are in** (owner, 2026-12-24: they come after the helm), whatever is in a shuttle's way stops it, harmlessly.

**Resolution on impact (later pass, with collisions):** relative velocity and mass at contact resolve to a real impact force, applied as structural force to the walls at the point of contact — the same way a blast applies it (`explosives-destruction.md` §2).

**A breach ties into atmospherics exactly like any other hull breach** — decompression happens the way it already would for a blown station wall, no new atmospherics-adjacent mechanic invented. Same deliberate decoupling precedent Area already set for atmospherics generally (`area.md` §4).

**Crew aboard a section that takes a hard impact** take brute damage and a knockdown, reusing the per-limb damage model (`health.md` §2) and knockdown (`combat.md` §5) — this doc only establishes that a bad landing has a real, physical cost to the people inside it, not that it invents a new impact-response system from scratch.

## 7. Power

As in SS13 (owner, 2026-12-24), most shuttles just have power. Their Areas are marked **needs no power** (`area.md` §5): lights, doors and consoles always work, with no APC, cable or generator aboard. Nobody has to wire up a shuttle that only flies for a few minutes.

| Power | Shuttles |
|---|---|
| **Needs none** | Evacuation (its first pass runs on a full APC, §1), arrivals, escape pods, cargo, the small mining shuttle, the Nuclear Operative shuttle |
| **Makes its own** | The large mining shuttle, pirate ships, abandoned ships, and any shuttle the crew builds |

**A ship that makes its own power** works like a small station: an APC in its Area, fed by a generator aboard (`electricity.md` §4). If that fails, its lights go through the same Normal / Emergency / Dark states as a station room's (`rendering-lighting.md` §4).

**The engines make no electricity**, and a docked shuttle doesn't draw from the station's grid.

## 8. HUD touchpoints

No new permanent chrome, consistent with the rest of this project.

- **The helm console's screen replaces the HUD while it's open**, the same as every machine screen (`main-hud.md` §4). (Later pass, with manual flight.)
- **The radar/proximity readout is a real sensor display, not an abstract minimap** — relative positions and velocity vectors of real nearby objects, the same "if you can't point to the real thing it represents, it doesn't belong on screen" rule the hacking interface's panels already follow (`hacking-interface.md` §1).
- **A docking-alignment guide** appears only when near a port in range — a real "line it up" visual, not a hidden auto-snap.
- **Two new alert-stack entries**, following the existing hidden-until-relevant pattern (`armor.md` §6 set this precedent for low-resource/breach warnings): a collision-imminent warning during manual flight, and a hull-breach warning.

## 9. Worked example — emergency shuttle, first pass

The emergency shuttle is a shuttle instance on a scripted route between a station dock and CentCom. What calls it, the two countdowns and the point of no return are `round-end.md` §3's job; this doc supplies the shuttle.

| Step | What happens | Shuttle state |
|---|---|---|
| 1 | The Captain calls the shuttle at the communications console (`round-end.md` §3) | Arrival countdown runs; the shuttle is still away |
| 2 | The arrival countdown ends | The shuttle has dropped out of hyperspace in front of the evac dock, slows down, and docks at that moment |
| 3 | The departure countdown runs; crew board | Docked, doors open |
| 4 | Departure — the point of no return | Doors close and the escape roster is locked. The shuttle undocks and backs off slowly, stops, charges its engines, and jumps into hyperspace |
| 5 | Transit | Hyperspace; nobody can steer or board it. It drops out just before CentCom |
| 6 | Arrival at CentCom | The round ends (`round-end.md` §2) |

**Going into hyperspace and out of it** (owner, 2026-12-27) shakes the view of everyone aboard and throws whoever isn't in a seat off their feet for 5 seconds, as in SS14 (`ShuttleSystem.FasterThanLight.cs`). Outside, the stars give way to hyperspace rushing past. The engines burn in their cones: low in flight, building up as they charge, in full in hyperspace.

**Later pass — a hijacked evac run.** With manual flight in, an antagonist can reach the open helm mid-transit, take control, and ram the station: a real collision applies structural force to the shuttle's and station's walls (§6), the struck section decompresses, and crew there take impact damage and a knockdown. Autopilot resumes once they're removed from the helm.

## 10. Other shuttle types (framework generality, not fully spec'd)

Kept brief — the point of §§2–8 is that none of this needs re-deriving per type:

- **Mining/exploration shuttles** — manual-piloted by default, since flying somewhere is the point of the trip; same helm, same collision model.
- **Cargo shuttles** — automated hauling on a fixed route, structurally identical to the emergency shuttle's autopilot behavior, just without the round-end hook. Its use is in `cargo.md` §6; cargo's first pass doesn't need it (`cargo.md` §2).
- **Nuclear Operative shuttle** — manual-piloted by default, same reasoning as mining/exploration; starts docked off-station. A later pass of `antagonist-content.md` §6 (operatives start on a spawn pad in the first pass).
- **Escape pods** — the minimal case: autopilot-only, likely no helm console object at all, so manual override simply isn't reachable rather than being specifically disabled.

None of these need a new system — they're the same shuttle framework with different route/helm/access configuration, the same way armor's fire suit and ballistic vest are one absorption model with different numbers (`armor.md` §1).

## 11. Integration notes

| Shuttle element | Touches existing / needed system |
|---|---|
| Interior tiles and areas | Area's model, attached to the moving shuttle (`area.md` §2, §5) |
| Hull damage | Per-tile structural stages (`explosives-destruction.md` §3) |
| Docking as an Area-boundary connection | Door-as-Area-seam precedent (`area.md` §3) |
| Route obstacle detection | Station and shuttle geometry along the route |
| Hull breach | Atmospherics (black box, decoupled per `area.md` §4) |
| Impact damage to crew | Per-limb damage (`health.md` §2); knockdown (`combat.md` §5) |
| Shuttle power | Areas that need no power; Area → APC for ships that make their own (`area.md` §5) |
| Power loss lighting, on ships that make their own power | Existing three-state Area lighting model (`rendering-lighting.md` §4) |
| Helm console screen | Replaces the HUD (`main-hud.md` §4) |
| Helm/area access gating | Existing ID/access system (`area.md` §5) |
| Camera network | Area's stable-id camera grouping (`area.md` §5) — confirmed compatible, no change needed |
| Evac call/timer/point of no return | `round-end.md` §3 |

## 12. Out of scope for this pass

- Round-end's call/timer/point-of-no-return logic itself — defined in `round-end.md` §3
- **Later passes after the first pass (§1):** manual piloting and the open helm (§5), autopilot obstacle handling (§4), collisions (§6), crew-built shuttles, ships that make their own power (§7), cargo, mining and Nuclear Operative shuttles and escape pods (§10)
- Exact numeric values — thrust, mass, integrity, impact-damage thresholds, velocity caps (a balancing pass, not a design decision)
- Full physics/netcode implications of continuous shuttle movement and docking under multiplayer prediction (an implementation question)
- Ship-to-ship weapons or shuttle combat (plausible for some gamemodes, not a base mechanic designed here)
- Exact roster of shuttle types beyond the sketches in §10
- Destination content itself (asteroid fields, exploration sites) — map/content authoring, not a mechanic
- Cargo economy specifics — `cargo.md`
- Shuttle ownership/manifest/trading systems

