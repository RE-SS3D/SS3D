# Observer & Ghost — design document

> Status: active

Formalizes a system four other docs have already been leaning on without ever specifying it: death's consciousness-detach (`death-cloning-respawn.md` §2, with one narrow exception carved at §5), the AI/cyborg mid-round re-entry prompts (`ai-cyborgs.md` §7), and the observe-only lobby entry point (`lobby.md` §7) — all deferred to "the observer/ghost UI," first flagged out of scope in `main-hud.md` §13. Each of those docs independently built its own narrow, on-demand prompt rather than the real thing. This doc is the real thing: it names the single mechanism underneath all three prompts, and defines the free-roam camera/meta layer itself for the first time.

## 1. Design philosophy

Two things converging, not one.

First: ghosts are **pure meta**, not physical. Everywhere else in this project, the rule has been "make it a real, physically simulated thing" — but a ghost isn't a thing, it's the deliberate absence of one. Treating it as its own category, invisible and undetectable to the living, keeps the living simulation's information economy honest — nothing a dead player learns can leak back into a round still being played by people who are still at risk. That's not a diegetic-feedback question, it's a fairness one, and it gets a different answer than the rest of the project for that reason.

Second: **one shared mechanism, not three.** Being revived in your own body, becoming the AI and becoming a cyborg look like three separate features, but they are the same event: a ghost's consciousness attaches to an available body. None of the docs behind them named the thing underneath. This one does, and gives it exactly one more application worth having: possessing an anonymous ghost-role body (a drone, say) discovered by flying near it, using the same event with a different gate.

## 2. Entering ghost state

**An observer is a ghost.** There's one spectator state in this game, not two: the ghost a player becomes when they die is the same thing a player chooses from the lobby when they'd rather watch.

- **Death.** Per `death-cloning-respawn.md` §2 and `health.md` §4, consciousness detaches at the moment actual death is reached (not merely critical) — automatic, no choice involved. The ghost appears where the body fell.
- **Observe from the lobby.** Per `lobby.md` §7, a player can choose not to take a body at all. The Observe button puts them **straight into a ghost**, with no reserved possession path waiting for them — no corpse, no body being revived, no AI/cyborg opt-in — since none of those exist for an identity that never had a body.

### What a ghost can and can't do

§3 has the details:

- it has a **free-flying camera** that passes through everything;
- it **sees everything** the living world shows;
- it **hears every radio channel and announcement** without a headset (`comms.md` §6, §8), as /tg/station's ghosts do;
- it **can't change** anything: it can look at a machine's screen but not press it (§3);
- it **can't speak to the living** — out-of-character chat (`comms.md` §7) is the only channel it has.

Possession (§5) is a later pass.

## 3. The ghost's screen

No body means no diegetic surface to hang feedback on — the same problem the AI's screen already solved for itself (`ai-cyborgs.md` §8), just resolved differently here. The AI still has fixed camera feeds tied to a real network; a ghost has none of that constraint. So this is a genuine third category, distinct from both main HUD's minimal-chrome doctrine (no living body's world-state to protect) and lobby's dense-panel doctrine (there *is* a world here, fully rendered) — closer to an unconstrained director's camera than either.

- **Free-flying camera.** No collision — moves through walls, floors, hull, open space. Adjustable speed.
- **Ghosts look like ghosts to each other.** A faint, glowing, see-through figure whose arms, sleeves and tail drift behind it, swing when it stops, and wobble with its movement, thinning out toward the tail. /tg/station's ghost is the precedent: a translucent sheet that bobs as it floats and passes through walls. The 3D version adds the trailing motion and a glow where it passes through a wall, because a translucent figure alone reads as a dim, frozen model in 3D (2026-12-06). It casts no shadow.
- **Fully invisible and undetectable to the living**, and to every living-side instrument: no footstep audio, no motion-tracker ping, no camera-feed visibility, nothing. This is the direct consequence of §1's fairness principle, not an oversight to patch later.
- **Follow-lock.** An ability-bar slot opens the jump's player list for a follow; picking someone sets the ghost circling them, one turn every 2 seconds, and the camera watches them rather than the circling ghost. Moving, using the slot again, or the target going ends it. Other ghosts see the ghost circle. Precedent: /tg/ `ManualFollow` → `orbit()` (`code/datums/components/orbiter.dm`, rotation 20 deciseconds) from the orbit menu, which lists the same people as the jump; the camera on the target is the 3D change, since a camera on the circling ghost would wobble (issue RE-SS3D/SS3D#1914, owner 2026-12-20). First pass: players, corpses and ghosts from the list; following any object waits for a double-click on it.
- **Pointing.** A ghost points with the same middle click as the living: the arm rises on the ghost and the "X is pointing at Y" line goes to ghosts alone. /tg/ `observer.dm` `_pointed` is a visible message from an invisible mob, so only those who see ghosts read it. Nothing about it reaches the living (§1).
- **Darkness.** An ability-bar slot steps through how much of the dark the ghost sees: the station's own lights, dim, bright, fullbright, then back. A ghost starts at dim, so it sees better than the living unless it chooses not to. Precedent: /tg/ "Toggle Darkness" and the observer's `LIGHTING_CUTOFF_MEDIUM` default (owner, 2026-12-20). Client-side only; the level is kept between rounds.
- **Hide ghosts.** An ability-bar slot steps through which ghosts you see: all, only your own, none, then back. Hiding a ghost also hides what floats over it: its dead chat bubble and its action lines, such as its pointing. Its words still land in the out-of-character column (§4). It changes only your own view, and every new ghost starts with all shown, so nobody misses other ghosts over a choice from an earlier round. Precedent: /tg/ `observer.dm` "Toggle Ghost Vision", which is on or off; the step that keeps your own ghost is ours (issue RE-SS3D/SS3D#1955).
- **Machine screens.** A ghost clicks a machine within 15 m to open its screen, view-only: it sees the screen and its updates, marked VIEW ONLY, and nothing it presses does anything. Precedent: /tg/ `/obj/attack_ghost` opens the UI, and `tgui/states.dm` gives an observer `UI_UPDATE` within its view (issue RE-SS3D/SS3D#1918). A handheld's screen (a health scanner, a destination tagger), an operative's uplink and a wire panel are not a machine's own screen, so ghosts don't get them.
- **Admin Interact.** An admin ghost has one more slot: while it is on, a machine screen it opens works for it, the lock included, as the AI's does. /tg/'s admin "AI Interact" toggle (`isAdminGhostAI`, `HAS_SILICON_ACCESS`). Off by default, as in /tg/, so an admin watching a screen never changes it by accident (owner, 2026-12-20); every use goes to the admin log (`admin-tools.md` §4).
- **No physical footprint.** Cannot open doors, trigger sensors, be struck, or otherwise causally touch the living simulation, full stop — with exactly one exception, the Possession event in §5. A machine screen a ghost opens is only shown to it (§3); an admin ghost's Admin Interact is admin tooling (`admin-tools.md` §4), not a ghost's.
- **Jump to a player.** The ghost picks a player from a list and moves there at once, landing on them; the camera is not locked afterwards (that's follow-lock). The list has the living (the Downed and critical among them, listed as Alive with no mark), player corpses and other ghosts, by character name and job; a dead player is one row, their body, and their ghost shows only once the body is gone (owner, 2026-12-07, so many deaths don't double the list); someone who only observed shows by account. It's an ability on the ability bar (`main-hud.md` §8a). Precedent: /tg/ `jumptomob` and the orbit menu's groups (`code/modules/mob/dead/observer/observer.dm`, `orbit.dm`). Owner, 2026-12-07.
- **Antagonists are marked for ghosts only while respawn is off.** /tg/ shows ghosts who the antagonists are (`orbit.dm` `get_antag_data`). Where the server lets ghosts respawn, a ghost could carry that back into the round, which §1 forbids, so there the list shows them as ordinary crew (owner, 2026-12-07).
- **Permanent chrome:** the out-of-character column where dead chat shows (§4), a nearby-ghosts indicator, once those exist, and the ability bar (jump, follow, darkness, Hide ghosts, and Admin Interact for admins). That's the entire fixed UI. Everything else is the free camera itself.

## 4. Dead chat

- A meta channel for ghosts and observers, one more channel in the same out-of-character column as OOC (`comms.md` §7), not a second chat system. **Admins read and write it too**, so they can moderate it, **except while they play a living body**: the moment an admin takes one, dead chat turns off for them, and they can turn it back on for that life (2026-12-01).
- **A line names the character the ghost joined as**, not the account: dead chat is still the round's story, told by the people who were in it. Someone who only ever observed has no character, so their account shows.
- **Not proximity-gated.** Unlike local speech, this is explicitly non-positional — it's meta, not diegetic, consistent with ghosts being invisible in the first place. A ghost's line also shows as a bubble over it to the ghosts who can see it and haven't hidden it (§3; owner, 2026-12-14, `comms.md` §7); the line itself still reaches every dead chat reader.
- **No path from dead chat into the living simulation, ever.** The one exception is a playing admin who turns it back on, trusted not to carry what they read there into play. Any leak here undermines the entire premise of choosing invisible, undetectable ghosts in §1.

## 5. Possession — the canonical mechanism

One event: a ghost's consciousness attaches to an available body. Ghost state ends; the player now controls that body with whatever HUD/systems it normally has. Two ways to trigger it:

**a) Reserved, on-demand prompt (identity-linked).** A body specifically tied to *this* ghost's own identity becomes available, and a dismissible prompt fires regardless of where the ghost's camera currently is — not a forced camera-yank, since a ghost mid-spectate shouldn't be interrupted against their will. This doc doesn't touch any of the three existing triggers or their gating logic, only their shared shape:
 - Revived after brain death — `death-cloning-respawn.md` §5, `surgery.md`
 - Become-AI — `ai-cyborgs.md` §7
 - Become-cyborg — `ai-cyborgs.md` §7

**b) Proximity discovery (open, anonymous).** Certain unoccupied bodies in the world — ghost-role bodies — are flagged possessable by any ghost who flies close and interacts, discovered the same way any world object is discovered: by looking at it, not by a spawn-in menu. On interaction, a plain confirm prompt: "Possess this body?"

 A ghost-role body must be a real, already-existing, unoccupied object placed in the world by some *other* system — a drone fabricated per `crafting.md` §3's job-state pattern, say — never conjured by this system out of nothing. It keeps whatever stats and behavior its originating system already gave it (a fabricated drone's real integrity and power draw) rather than getting a parallel ghost-role stat block invented here.

**Leaving a possessed body** works exactly like dying does — detaches back to ghost state per §2, no special penalty beyond having lost that body.

**Any living thing can hold a player** (owner, 2026-12-21): a person, a creature, a bot, the engineering borg. A player is in one body at a time, and the body decides what they can do in it: a carp swims, bites and has no hands. While a player is in a creature its own behaviour stops, and starts again once they leave. When the body dies, or is taken away, its player becomes a ghost where it stood. Precedent: /tg/ `code/datums/mind/_mind.dm` `transfer_to`, and `code/datums/ai/_ai_controller.dm`, which switches a creature's AI off while a player is in it. Until ghost roles are designed (§9), only an admin puts a player in one (`admin-tools.md` §5).

## 6. No defibrillator reconnection

A ghost exists only once the body has died — brain function at zero (§2, `health.md` §4). That's past the point a defibrillator can help (`death-cloning-respawn.md` §3): defib works in the window between the heart stopping and brain death, while the player is still in their body. So a ghost is never pulled back into their original body by a defib; the ways back are the possession paths in §5 (revival surgery, cyborg conversion) and, where the server allows it, respawn (`death-cloning-respawn.md` §6).

## 7. Integration notes

| Observer element | Touches existing / resolves |
|---|---|
| Death → ghost detach | `death-cloning-respawn.md` §2 |
| Revival prompt | Reserved possession path, for the paths in `death-cloning-respawn.md` §5 |
| Become-AI / become-cyborg prompt | Reserved possession path, formalizes `ai-cyborgs.md` §7 |
| Observe entry | `lobby.md` §7 |
| Dead chat | One more channel in the out-of-character column, `comms.md` §7 |
| Ghost-role body stats/behavior | Whatever system spawned it (e.g. `crafting.md` §3 fabricator job-state) |
| Round end | `round-end.md` §5 paints its summary over ghosts and the living alike |

## 8. Worked examples

**Death → revival surgery:**

| Step | What happens | Ghost state |
|---|---|---|
| 1 | Player dies in a firefight | Consciousness detaches; free camera and dead chat begin, invisible to the crew still fighting nearby |
| 2 | Player flies off to watch how the fight resolves | Talks to two other ghosts in dead chat, unseen by anyone living |
| 3 | A surgeon in medbay revives the body (`surgery.md`) | Reserved prompt fires, offering the player their body back, regardless of where the camera currently is |
| 4 | Player accepts | Possession fires; ghost state ends, player is back in their own body with a normal HUD |

**Never took a body, drone possession:**

| Step | What happens | Ghost state |
|---|---|---|
| 1 | Player chose observer at lobby | Enters ghost state directly — no corpse, no reserved path exists |
| 2 | Flying through maintenance, spots an idle drone an engineer fabricated earlier | Approaches and interacts |
| 3 | Confirms "Possess this body?" | Possession fires; player now controls the drone with its real existing stats — limited tool loadout, no vitals, real battery drain |
| 4 | Drone runs out of charge and shuts down in a maintenance tunnel | Detaches back to ghost state, no penalty beyond losing that body |

## 9. Out of scope for this pass

- Exact roster of ghost-role body types (drones, mice, pAIs, hostile simple mobs, etc.) and their individual stat blocks — a content/balancing pass, not a mechanic
- Any future method for the living to detect or perceive ghosts (a medium-type ability, a specific antagonist power) — this pass commits to fully invisible and undetectable; a later addition would need its own justification against §1
- Admin/staff observer tooling (godmode, stealth observation) — designed in `admin-tools.md` §4, built on this doc's ghost framework. Jump-to-player is no longer admin-only: every ghost has it (§3, 2026-12-07)
- Ghost cosmetic customization (appearance, trail effects, etc.) — no gameplay weight
- Possession by a ghost itself (§5) — a later pass
- Following any object, not only a listed player (/tg/ double-click to orbit)
- The round-end summary screen and transition logic itself — this doc only supplies the camera/state framework round-end will use; the content and transition mechanics are `round-end.md`'s job

