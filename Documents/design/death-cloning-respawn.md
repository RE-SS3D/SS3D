# Death, Cloning & Respawn — design document

> Status: active

Defines what comes after death: field revival, the later revival paths, and respawn. Builds on the single death trigger and revival window already defined in `health.md` (§4, §6), and reuses the per-zone armor coverage from `armor.md` §2 and Area's power derivation from `area.md` §5.

## 1. Design philosophy

**Defibrillation reuses combat's zone/armor model.** Pad placement targets the chest zone like any other hit; armor covering that zone blocks contact the same way it blocks incoming damage. One coverage check, two consumers, not a device-specific special case.

This doc also draws a symmetric line to health's. Health defined the one canonical trigger that ends a life: brain function reaching zero. This doc defines the one canonical state that ends a *story*: no brain left to bring back (§6). Everything between those two points is real, playable recovery, not a percentage roll standing in for one.

## 2. What death is, and isn't

Not redefined here — brain function reaching zero remains the sole trigger (`health.md` §4). What this doc adds is what happens on either side of it:

- The body becomes a corpse: a physical object in the world, carrying whatever wound and organ state it had at the moment of death, same rendering rules as a living character's damage (§5 of the main HUD doc).
- The player's consciousness detaches and they become a ghost where the body fell (`observer.md` §2).
- Death is not automatically permanent. Cardiac arrest is the fast track toward it, not the event itself (health §4) — that's the real physical window defibrillation interrupts (§3). Revival surgery and cyborg conversion offer a path back even after brain death has fully finalized (§5), as long as the state in §6 hasn't been reached.

## 3. Defibrillation — field revival

**The window:** unchanged from `health.md` §4 — cardiac arrest cuts brain oxygen and brain function starts dropping quickly, but doesn't reach zero instantly. Defib restarts the heart inside that window. Past it (brain function already at zero), defib does nothing until revival surgery has repaired the brain (`surgery.md` §3) — no exception, no partial effect, matching health's rule that there's exactly one death trigger and no backdoor around it.

**Pad placement:** targets the chest zone specifically, reusing the existing seven-zone system (`main-hud.md` §6) rather than a bespoke hit-check.

**Blocked by armor:** a chest piece with active coverage (`armor.md` §2) blocks pad contact — it has to be removed or already breached before the pads can do anything. This is the same per-zone coverage check combat already runs on a hit, not a second system to maintain.

**Charge:** the unit runs on a real internal battery, depleted per shock, recharged on a wall-mounted dock that draws from its Area's APC (`area.md` §5) — same derivation every other powered device already uses.

**Using it on a beating heart isn't free.** A shock to a heart that's still running causes real burn damage rather than doing nothing — a genuine reason not to spam-click it on an ambiguous case, the same physical-cost logic that already discourages spam via melee's windup/recovery (`combat.md` §2).

**Failure is visible, not silent.** Past the window, the unit gives a clean diegetic "no response" readout — a real failure state read off real values, the same discipline the hacking interface and fabricator screens already follow, not a hidden check the player can't see.

**It doesn't heal.** Defib restarts the pump; it doesn't fix what stopped it. Field or surgical treatment (health §6) is still needed afterward for whatever caused the arrest in the first place.

## 4. DNA records

> **Superseded 2026-12-01.** DNA records existed to feed cloning, which is dropped (§5). Nothing here needs a genetic record any more.

What still holds is how crew records behave, because other docs build on it: they live on the station's records consoles as a real, breakable database, destructible in an explosion or by sabotage like any other physical station system. They last for the round and are never a save file sitting outside the simulation. Protecting the records matters precisely because they're physical.

## 5. Cloning

> **Superseded 2026-12-01.** Cloning is dropped, following SS13 as /tg/station plays it today, which removed it. After death, revival comes from the defibrillator (§3), and later from revival surgery (`surgery.md`) and cyborg conversion (`ai-cyborgs.md` §7). Other docs that mention cloning or the clone-ready prompt read as referring to those paths until they're next revised.

**What the later paths have in common.** Both are for after the defibrillator's window has closed. Revival surgery brings back the same body: a short repair of the brain, then the defibrillator (`surgery.md` §3). Cyborg conversion puts the character's brain in a machine. Both need that brain, so neither goes past §6 (owner, 2026-12-23). The player waiting as a ghost is asked before they are put back into a body: the possession prompt `observer.md` §5 defines.

## 6. Permanent death & respawn

**The one canonical unrecoverable state**, symmetric to health's single death trigger: the brain is gone. A corpse keeps its brain, so do a severed head and a gibbed body's remains (`health.md` §4), and any of them leaves something to work from. A body dusted or burnt to ash leaves nothing to work from: bare bones hold no brain. The state is physical and inspectable, the same "let the world carry the information" rule already governing everything else in this project. There's no ambiguity to roll against.

**Respawn is a session mechanic, not a physical one, and this doc says so plainly** — the same honesty the comms doc already applies to OOC (§7): it's not happening in-fiction. **It's a server setting** (`round-config.md` §2), **off by default** as in SS13: a dead player watches the rest of the round as a ghost. A test server turns it on. When it's on, a ghost may, after a cooldown, **latejoin as a new character** through the lobby's ordinary latejoin (`lobby.md` §7).

**Respawn is a new person**, not a resurrection — no claimed continuity with the previous character.

**Respawn is not reconnecting.** A player who disconnected and comes back reclaims their own living body (`networking.md` §3); that's never a respawn and never needs the setting.

## 7. HUD & feedback touchpoints

- **Critical/dying feedback** (heartbeat audio + synced pulse, `main-hud.md` §5) is unchanged and unextended here. The moment brain function hits zero, that feedback simply stops — the absence of the heartbeat is the tell, not a separate "you died" overlay stacked on top of it.
- **Defib use:** a real diegetic shock effect, and the heartbeat audio (personal tier, `audio.md` §4) picking back up on success — or the clean "no response" readout on the unit (§3) if not.
- **Being brought back:** a ghost whose body is revived after brain death gets `observer.md` §5's possession prompt.

## 8. Integration notes

| Element | Touches existing / needed system |
|---|---|
| Death trigger | Brain function reaching zero (`health.md` §4) — unchanged, not redefined here |
| Defib window | Cardiac-arrest-to-brain-death window (`health.md` §4) |
| Defib pad placement | Seven-zone system (`main-hud.md` §6) |
| Defib blocked by armor | Per-zone coverage (`armor.md` §2) |
| Defib charge/recharge | Area → APC derivation (`area.md` §5) |
| Revival surgery | `surgery.md` |
| Cyborg conversion | `ai-cyborgs.md` §7 |
| Return prompt | Reserved possession prompt (`observer.md` §5) |
| Critical/dying feedback | Unchanged (`main-hud.md` §5) |

## 9. Worked examples

**A — Defib save (continuing the exact chain `health.md` §8 started):**

| Step | What happens | State |
|---|---|---|
| 1 | Untreated bleeding drains blood volume; oxy debt climbs; heart eventually fails | Cardiac arrest, brain function starts dropping fast (health §4/§8) |
| 2 | A teammate reaches the patient inside the window | Chest zone exposed — armor already removed or never breached there |
| 3 | Defib has charge, pads placed on the chest zone | Shock delivered |
| 4 | Heart restarts before brain function reaches zero | Heartbeat audio resumes; patient is stable but still whatever caused the arrest — bleeding still needs a bandage, blood volume still needs a transfusion |

**B — Permanent death → respawn:**

| Step | What happens | State |
|---|---|---|
| 1 | A character touches the supermatter and is dusted | No body and no brain: the state in §6 |
| 2 | The player watches as a ghost | On a server with respawn off, for the rest of the round |
| 3 | On a server with respawn on, the cooldown passes | They may latejoin as a new character, a session mechanic, not an in-fiction event (§6) |

## 10. Out of scope

- The ghost experience itself (`observer.md`)
- Exact numeric values — defib charge capacity and recharge rate, respawn cooldown (a balancing pass, not a design decision)
- Antagonist- or gamemode-specific permadeath rules (server/gamemode policy, not a base mechanic)
- Corpse decomposition over time (not modeled; only losing the brain disqualifies, not elapsed time)
- Cryostorage as a holding state for logged-off characters — designed in `cryogenics.md`, a genuinely separate "pause" mechanic, not a revival path
- Cybernetic revival paths beyond cyborg conversion

