# Disposal — design document

> Status: active

BYOND's disposal system is close to a pure engine artifact: items and players vanish into an invisible off-map pipe layer and teleport across the station after a short delay, with nothing about the transit actually happening in the world. This doc rebuilds it as a physical network — reusing the cable/backbone pattern already established for power (`electricity.md` §3) almost wholesale — and gives it a real hook into Cargo's exporting loop (`cargo.md` §7), which is what makes disposal worth having as more than flavor. People ride it too (§8).

## 1. Design philosophy

Same split the electricity doc found in its own domain applies here almost exactly:

- **A network you can trace, cut, and sabotage is good design** — the same "physical causation over hidden RNG" principle already committed to everywhere else, just applied to waste and mail instead of power. Cutting a pipe to catch someone dumping evidence should feel like cutting a pipe, not toggling a detection flag.
- **Instant, invisible, off-map transit is the artifact.** It exists because BYOND had no other cheap way to move a sprite across the map. This doc replaces it with real transit time along a real network.

Two rules fall out:

1. **An item entering the network is a real object on a real path**, not a state flag that resolves after a timer. It can be found mid-transit if the pipe carrying it is cut open.
2. **Routing follows the pipes, not a lookup.** A junction forwards an item down whichever connected branch leads to its tag's destination — the same "what's physically connected" logic as the cable network (`electricity.md` §3), not a bespoke pathfinding system.

## 2. The disposal unit (chute)

A physical hopper/funnel machine, placed in departments and public areas. It works as /tg/'s disposal unit does: what goes in stays in the unit until the unit flushes.

**Going in** is a plain interaction: drag an item onto the unit, or use it on the unit. A bag goes in whole, with what it holds; a trash bag used on the unit empties into it in one go instead (`cleaning.md` §5). A click with an empty hand opens the unit's window.

**Coming back out.** Anyone in reach can eject everything the unit still holds, onto the floor beside it. The window doesn't list the contents, and examine up close says only that something is inside. Once flushed, it is in the pipes (§5).

**Flushing needs pressure.** A pulled handle flushes three and a half seconds after the unit is pressurized (owner, 2026-12-16), the lamps flashing meanwhile, and lifting it in that time calls the flush off. Until the flush takes its load, things and people still go in: pull the handle, climb in, and it takes you. A loaded unit left alone flushes itself about once a minute. A flush empties the pressure and starts the pump again, even if it had been switched off; building up takes about a minute and a half. Everything in a flush leaves together, with /tg/'s flush sound, and each item travels to its own destination (§4).

**Air and power.** The pump fills the unit with air from its own tile, as /tg/'s does: building pressure takes a little out of the room, and the flush carries it down the pipe to wherever it comes out. In a vacuum a unit never pressurizes. It draws a little power from the area's APC and works without it, window and lamps included (`electricity.md` §4).

**What it shows.** The window has the state (ready, pressurizing, off), a pressure gauge, the handle, Eject and the pump switch. Three lamps on the unit tell a passer-by whether it is pressurizing (blinking) or ready (steady), whether something is inside, and whether the handle is pulled; examine says the same. A flush about to go flashes the lamps. The lids move for a flush and for nothing else: putting something in is only a rustle, and ejecting is silent (owner, 2026-12-16).

**Thrown in.** Something thrown at a unit usually drops in, and sometimes bounces off the rim.

**Nowhere to go.** A unit with no pipe under it still takes things, and a flush throws them back into the room. A pipe that reaches no outlet carries them to its open end and throws them out there.

**Sized by size class, not by an "item" flag.** The chute's accept check keys off inventory's five-tier size-class field (`inventory-storage.md` §4) rather than a type tag. A body is the largest thing that goes through (§8).

**Some units are ID-locked.** A secure evidence chute in Security, for instance, uses the same ID lock as a cargo crate or a locker (`cargo.md` §5, `id-access.md` §6) rather than a bespoke lock. The lock covers putting in and taking out.

## 3. The pipe network — physical distribution

**Pipe segments are real, placeable, cuttable tile objects.** Use a stack of pipe segments on a floor tile to lay one, the same way cable coil lays cable (`electricity.md` §3); cut it with the same tool. Map authors place pipe in the Map Editor (`creative-mode.md` §4).

**Visible, not buried.** Recommend running pipe along walls and ceilings in maintenance corridors as an observable industrial fixture — glass-paneled sections where practical — rather than hidden entirely under the floor. This matters for the same reason electricity's cable is a real object instead of an abstract graph edge: a player should be able to look at a pipe run and reason about where it goes, and watching a package visibly travel past is worth the modest art cost.

**Junctions route by tag.** A junction reads the destination tag on whatever's currently passing through it (§4) and forwards it down the correct connected branch (§1).

**Cutting a segment is real sabotage.** Same tool interaction as cutting cable. Whatever's currently in transit through that segment spills out physically at the cut, immediately — no hidden loss, no percentage chance of recovery. Anything still behind the cut comes out at the break when it gets there. This directly enables the detection loop in §7.

## 4. Tagging & destination routing

At or near a chute, a quick tagger interaction lets a player attach a destination label before dropping something in — a real, examine-readable property on the object itself (`examine.md` §5, §7), the same "manifest is printed on the object" convention Cargo's crates already establish (`cargo.md` §5), not hidden metadata.

- **No tag** → routes to the main disposal outlet (§6) by default.
- **Tagged for a department** → routes via junctions toward that department's local outlet.
- **Tagged for a restricted destination** (e.g. Security evidence lockup) → may itself require the sender to hold matching access, reusing the existing ID/access system rather than a new permission layer.

## 5. Transit

An item entering the network rides along the routed pipe path at a reasonably brisk pace — not a physics simulation inside the pipe.

**First pass: transit is hidden.** In this pass items travel out of sight and reappear at the far end; they're still really in the pipe, so cutting a segment spills whatever is in it (§3). **Seeing a package travel past** a glass-paneled section is a later pass.

**Travel time scales with real distance along the routed path** — a package tagged for the far side of the station takes longer than one dropped a few rooms from its destination, the same "real transit time, not a teleport" principle the cargo shuttle's round trip already established (`cargo.md` §6).

**Multiple items travel independently and simultaneously.** Each is its own object on the network; nothing here is a single serialized queue that could bottleneck under load.

## 6. The outlet — and the Cargo hook

An outlet buzzes when something arrives, then a moment later hisses and throws it out in front, as /tg/'s does. The main, untagged outlet sits at a physical location in or adjacent to cargo bay — deliberate placement, not incidental, because it's what makes this doc worth designing rather than just flavor.

**Two real fates for arriving waste:**
- **Unclaimed after a short grace window** — physically ejected as a **real object**: out into space through the outlet's ejector, or onto the floor at the outlet if it has none. It never quietly despawns. If you throw something away and nobody intervenes, it's out there — drifting in space, or sitting at the outlet — not deleted.
- **Intercepted before ejection** — cargo or mining crew can sweep unclaimed disposal contents onto the export pad instead, feeding directly into Cargo's existing exporting loop (`cargo.md` §7): same appraisal, same ledger line, no new economy mechanic. This is the concrete payoff of the two systems sharing a location — routing junk through disposal instead of hand-carrying it to the export pad becomes a real, faster option, and untagged trash that would otherwise be silently discarded becomes a passive trickle of income if anyone bothers to catch it.

Tagged packages arriving at a department outlet simply sit there for pickup — no special handling beyond that.

## 7. Security & sabotage

Classic antag uses carry over directly: dumping a body or stolen goods down a chute, hoping it's ejected into space before anyone looks, or reaches an out-of-the-way outlet unnoticed.

**Detection is physical, never a hidden roll.** Security can eject a loaded unit before it flushes, search an outlet before its grace window expires, or — the payoff of §3 — cut open a suspicious pipe segment mid-transit to force its contents out at a chosen point, the same cable-cut detection pattern electricity already established for power sabotage (`electricity.md` §6). Whether something is found always depends on someone physically being in the right place at the right time, same principle as everywhere else in this project.

## 8. Riding the pipes

People fit in a unit and travel the pipes, as in /tg/ (owner, 2026-12-16). Nothing about the network treats a person differently from any other thing passing through it.

**Getting in.** "Climb in" sits among a unit's verbs for an empty hand, beside opening its window: it takes a couple of seconds, moving calls it off, and anyone watching sees it begin. Putting someone else in works the same way: drag them to the unit, then use the unit. Someone knocked down, unconscious or dead goes in like anyone else, and a shove that would knock a person down against a unit puts them in it.

**Inside.** It works like a seat you can't be seen in: you get out the way you get up from a chair, or just by moving, any time but during a flush. You can't use your hands, and you breathe the air around the unit. The flush takes you with it, the periodic one included, so hiding in one buys about a minute.

**In the pipes.** You move at the pipes' pace, unseen, with your view following. Nothing outside the pipe reaches you: /tg/ crosses a wall in a blink, and at this slower pace a wall or a breach on the way would choke a rider. Trying to move makes the pipe clang, loud enough for anyone near to find you. Cut the pipe where the rider is, or ahead of them, and that is where they come out.

**Coming out.** The outlet buzzes, hisses and throws the rider out with everything else (§6).

## 9. HUD touchpoints

No new permanent chrome.

- Dropping an item in is a standard Tier 3 combine interaction, same as everywhere else.
- The unit's window is an ordinary machine screen (`main-hud.md` §4), opened with an empty hand (§2).
- Tagging is a small in-world interaction at the chute, not a floating panel.
- Climbing in and putting someone in are ordinary timed interactions (§8).
- A tagged package's destination reads via examine (§4), same as a crate's manifest.

## 10. Integration notes

| Disposal element | Touches existing / needed system |
|---|---|
| Pipe segment as physical object | Same laying and cutting as cable (`electricity.md` §3); Map Editor placement (`creative-mode.md` §4) |
| Chute drop-in interaction | Plain drag or use-on (§2) |
| Unit window and lamps | Machine screens; work without power (`electricity.md` §4) |
| Junction routing | Physical connectivity, like the cable network (`electricity.md` §3) |
| Package tag / destination label | Examine system (`examine.md` §5, §7); manifest-as-physical-property precedent (`cargo.md` §5) |
| Locked/secure disposal unit | ID/access check (`id-access.md` §6), same lock as cargo crates (`cargo.md` §5) |
| Outlet → export pad | Cargo's exporting & selling loop (`cargo.md` §7) |
| Mid-transit interception / sabotage | Same cable-cut detection pattern (`electricity.md` §6) |
| Riding the pipes | Getting in and out like a seat (`main-hud.md` §7); shoving (§8) |
| Ejection into space | Existing vacuum-exposure hazard, reused not redesigned |
| Pipe segment placement/authoring | Creative mode's utility-routing tool (`creative-mode.md` §4) |

## 11. Worked examples

**A — Routine trash, caught by cargo:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | Engineer clears scrap from a repair job, drops it untagged into the nearest chute and pulls the handle | The unit flushes; the item enters the network, no destination tag |
| 2 | Routes through junctions toward the main outlet | In transit, travel time scaling with distance |
| 3 | Arrives at the outlet near cargo bay | Sits in the grace window |
| 4 | A cargo tech notices and sweeps it onto the export pad before it's ejected | Feeds into Cargo's existing appraisal/ledger loop — a real, attributable sale, not a background number |

**B — Tagged internal delivery:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | A chemist tags a package for Medbay before dropping it in | Destination label attached, readable via examine |
| 2 | Junctions route it toward Medbay's local outlet instead of the main one | In transit along a different path than example A |
| 3 | Arrives at Medbay's outlet | Sits for pickup, no ejection risk — tagged deliveries don't go to the space-ejection outlet |

**C — Security intercepts a cover-up:**

| Step | What happens | Disposal state |
|---|---|---|
| 1 | An antagonist stuffs stolen goods into a chute, untagged, and pulls the handle, hoping for space ejection | The unit flushes; the goods enter the network |
| 2 | A suspicious security officer, aware of the timing, doesn't reach the outlet in time | Grace window is closing |
| 3 | Instead cuts open a pipe segment along the likely route | If the item hasn't passed that point yet, it spills out right there — a real, physically-located find, not a lucky roll |

## 12. Out of scope for this pass

- Exact pipe throughput values (a balancing pass, not a design decision). Travel speed is /tg/'s, about twenty tiles a second.
- Congestion/priority resolution at a junction under heavy simultaneous traffic — the network is assumed uncongested for v1
- Struggling free of a pipe: /tg/ allows it only when movement stops, and nothing stops in a pipe here
- Full server-side logging of disposal contents beyond what security can physically discover by searching or cutting — server logging, cross-cutting infra

