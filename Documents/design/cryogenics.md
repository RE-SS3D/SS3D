# Cryogenics — design document

> Status: deferred

Defines a way to leave the round without abandoning your character: a voluntary pod that pauses the character and their inventory, frees their job slot, and lets them resume later in the round. The machine is named **cryostorage** (decided 2026-12-01), to keep it apart from the healing cryo pod, a medical machine (§6).

A player who disconnects without using a pod is `networking.md`'s case, not this doc's (§4).

## 1. Design philosophy

**This isn't a BYOND artifact needing replacement — it's a genuinely good idea that's never been given this project's treatment.** Unlike most of what this project fixes, SS13's cryostorage already solves a real multiplayer problem well: a player who has to log off shouldn't leave a defenseless, un-piloted body sitting in the world for someone else to exploit, and a department shouldn't stay short-staffed for an entire round because someone left without a way to hand the slot back. The idea survives the native-vs-leftover test cleanly. What it's never gotten is a real physical object, a real power draw, and a real inspectable state — the same treatment every other system in this project already has. That's this doc's job.

**Not death, not respawn — a pause on a living character.** `death-cloning-respawn.md` §10 already drew this boundary and this doc holds it: nothing here touches a dead character or a way of reviving one. A character in cryostorage is simply not being played right now, and stays exactly as alive as they were the moment they left.

**The mirror of observer's meta exception, pointed the other way.** `observer.md` §1 carves ghosts out of "everything maps to something physical" on purpose — a dead player is deliberately pure meta so their knowledge can't leak back into a round still being played by people still at risk. A paused character is the same category of deliberate exception for the opposite reason: administratively removed from live simulation not to protect information, but to protect a *living* character from being a stranded, exploitable object while nobody's actually playing them. Different reason, same shape: real while it matters, meta while it doesn't.

**Real physical footprint even though the pause itself is meta.** The pod is a real, powered, gauge-readable object. Who's inside, and since when, is a real fact — not a hidden despawn nobody could reconstruct.

## 2. Cryostorage — physical object

**Cryostorage** is a station-placed pod, sited in a cryostorage room, drawing power from its Area's APC exactly like every other powered device (`area.md` §5) — no separate power model invented for it.

**A real gauge, not a hidden state.** The pod's own internal temperature is a real, trackable value, using the real container temperature `chemistry.md` §5 defines — the same "world-carries-the-information" gauge convention the supermatter's integrity readout already established (`electricity.md` §2), not a UI-only status.

**Occupancy is real, examinable data.** A pod currently in use shows whose it is and how long they've been in it, readable via examine (`examine.md` §7) the same way any other labeled device already is — no separate crew-manifest-style lookup needed just to tell a pod is occupied.

## 3. Entering cryostorage — deliberate departure

A player walks to an unoccupied pod and interacts with it — a single confirm, not a multi-step or interruptible sequence, since nothing about leaving a round is adversarial.

**Whatever's currently worn or held goes with them.** The character and their equipped/carried inventory pause together as one unit, restored intact on return (§5) — no drop-everything-first requirement, no duplication or loss risk to design around.

**The character is administratively removed from live simulation** — the meta exception from §1, applied here. Nothing about them ticks while paused: no brute/burn healing or worsening (`health.md` §2), no toxin/oxy drift, no disease incubation or progression (`virology.md` §3–4), no reagent metabolism (`chemistry.md` §8). A character resumes in exactly the condition they left, deliberately — cryostorage is never a free heal, and never a hidden ongoing risk either.

**The job slot frees up the instant they enter.** Same as if they'd never taken it — lobby's latejoin flow already resolves against whatever's "currently open" (`lobby.md` §7), so a cryostorage-vacated slot needs no special handling there; it's just open.

**Crew manifest reflects it as a real, distinct fact.** The connection-status field the crew manifest tab already reads (`id-access.md` §2, `pda.md` §3) has a third value — in cryostorage — distinct from an ordinary disconnect. A crewmate can tell the difference between "stepped away safely" and "just vanished," the same "real, visible reason" standard this project runs everywhere else.

## 4. Automatic cryostorage — the abandoned-body case

> **Superseded by the 2026-10 review.** There is no automatic move to cryostorage after a grace period. A disconnected player's body stays where it is, asleep, for the whole round, and they can reclaim it any time (`networking.md` §3). Cryostorage is always the player's own choice.

## 5. Returning — resuming, not rejoining

Reconnecting while your character is still paused offers a direct resume: open the pod you entered and walk out, inventory and condition exactly as you left them.

**This is not lobby's latejoin flow.** Latejoin (`lobby.md` §7) is for picking a job when you don't already have one in this round. Resuming from cryostorage is the opposite case — you're not competing for your old slot, because you never stopped being that character. If someone else has since filled that job via ordinary latejoin, that's fine and expected; you're simply not part of that job's count anymore, the same way anyone who left the round any other way wouldn't be.

**Nothing runs while paused, so nothing to catch up on.** Per §3, every systemic clock stopped the moment they entered — there's no backlog of missed damage, hunger, or disease progression to resolve on return.

**A round ending before someone returns needs no special handling.** They simply weren't part of whatever happened while paused; round-end's own summary (`round-end.md` §5) reports real events, and a paused character generated none.

## 6. What this doesn't touch

**AI and cyborgs already have their own logoff-adjacent paths.** A cyborg recharges at its own dock (`ai-cyborgs.md` §6); the AI's driver-agnostic action interface (`ai-cyborgs.md` §9) already anticipates non-human or absent drivers. Neither needs this doc's mechanism, and this doc doesn't extend to them.

**The healing cryo pod is a different machine.** SS13 uses "cryo" for two things. The one here only pauses a character who is leaving. The other, the cryo pod, is a medical machine that heals a patient lying in chilled fluid; it belongs to medbay, not to this doc, and arrives as a later medical machine (`health.md` §9). Neither stands in for the other: cryostorage never heals, and the cryo pod never takes anyone out of the round.

**Death and respawn are entirely untouched.** A character in cryostorage is never dead; nothing here reads or writes anything `death-cloning-respawn.md` owns.

## 7. HUD & touchpoints

No new permanent chrome, same discipline as everywhere else in this project.

- The pod's temperature gauge and occupancy label render on the object itself (§2), examine-only otherwise — no dedicated cryostorage panel.
- The crew manifest's "in cryostorage" status (§3) is a small addition to an existing tab, not a new surface.
- Entering and leaving are single confirm interactions with no dedicated UI beyond the pod itself.

## 8. Worked examples

**A — Logging off cleanly:**

| Step | What happens | Cryostorage state |
|---|---|---|
| 1 | A player needs to log off, walks to the cryostorage room | Finds an unoccupied pod |
| 2 | Interacts, confirms | Character and held inventory pause together; job slot frees immediately |
| 3 | Crew manifest updates | Shows "in cryostorage," distinct from an ordinary disconnect |
| 4 | A latejoiner picks the now-open job | Ordinary latejoin resolution (`lobby.md` §7), no special-casing needed |

**B — Reconnecting and resuming:**

| Step | What happens | Cryostorage state |
|---|---|---|
| 1 | The player from example A reconnects mid-round | Their character is still paused in its pod |
| 2 | They resume directly, walk out | Same inventory, same condition as the moment they entered |
| 3 | Their old job may or may not still be theirs | Irrelevant to resuming — they're returning to their character, not applying for a job |

**C — Never returns:**

| Step | What happens | Cryostorage state |
|---|---|---|
| 1 | A character in cryostorage's player never reconnects | Character stays paused for the rest of the round |
| 2 | Round ends | Round-end's summary reports nothing about them — they weren't part of what happened (`round-end.md` §5) |
| 3 | Next round starts | Job slots reset entirely regardless, same as any other round transition |

## 9. Integration notes

| Cryogenics element | Touches existing / needed system |
|---|---|
| Pod power draw | Area → APC derivation (`area.md` §5) |
| Pod temperature gauge | Container temperature (`chemistry.md` §5); gauge convention (`electricity.md` §2) |
| Pod occupancy readout | Examine system (`examine.md` §7) |
| Job slot freeing on departure | Lobby's latejoin, already resolves against "currently open" (`lobby.md` §7) — no edit needed there |
| Crew manifest status value | `id-access.md` §2, `pda.md` §3 |
| Paused systemic state | `health.md` §2, `virology.md` §3–4, `chemistry.md` §8 — all frozen, not redesigned |
| A player who drops without a pod | `networking.md` §3 |
| Round-end reporting | `round-end.md` §5 (unchanged; a paused character simply isn't reported) |
| Meta-exception precedent | `observer.md` §1 (ghosts), mirrored here for a living character |

## 10. Out of scope

- **Pod count, capacity, and cryostorage-room siting** — a map-authoring/content question.
- **Any power-loss failure or hazard mechanic for the pod itself** — §2 establishes a real gauge; this doc doesn't invent a consequence for it running out.
- **Multiple cryostorage rooms or department-specific pods** — a plausible content variation, not load-bearing for this design.
- **Any bonus regeneration or degradation while paused** — deliberately excluded by §3/§5; nothing runs while paused, full stop.
