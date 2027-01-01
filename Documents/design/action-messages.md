# Action messages — design document

> Status: active

Defines action messages: the short line that tells you what someone just did — "Marcus Voss flicks the light switch", "someone in a red hardsuit plants something on the door", "you hear glass shatter". SS13 prints these into the chat log for nearly every action; SS14 shows them as brief popups. This doc decides which actions get one, who perceives it, and where it shows. Its sibling is `examine.md`, which covers what something *is*; this covers what someone *does*.

## 1. Design philosophy

**Animation shows the motion; the line names what it couldn't.** SS3D characters animate their actions, and the world carries a lot on its own — a door opening, a light coming on, a wound on the model (`main-hud.md` §1 rule 1). But an animation often shows only that someone did *something*. A hand reaching to the wall could be a light switch, an APC or a lock; a hand moving to someone's arm could be a bandage or a syringe. Where the onlooker can't tell **what was used, on what, and whether it worked**, a short line fills the gap. Where the world already said it, no line is needed.

**Not a chat log, not silence.** BYOND's version scrolls every action into the same box as speech and radio, so the important ones drown. Narrating nothing loses SS13's information density, which `vision.md` §3 says 3D must not cost. The middle path: a few momentary lines in one small stack on screen, and every one of them kept in the chat window to read back.

**Actions on people are always worth a line.** Trust, investigation and antagonist play all run on knowing who did what to whom. Whatever an animation shows, an action done to another person is always narrated.

## 2. What gets narrated

The test for any action: **could an onlooker tell from the animation and the world what was used, on what, and whether it worked?** If not, it gets a line.

- **Actions on another person** — always: treating, injecting, restraining, taking an item, attacking, examining them up close (`examine.md` §4).
- **Actions on objects where the animation is ambiguous** — flicking a switch, using a console, prying a crate, tagging a package, arming a device.
- **Not narrated** — actions the world already shows plainly: walking, picking an item off the floor in plain view, opening a door that visibly opens.
- **Pointing** (`main-hud.md` §7, owner request 2026-12-05) — always, public: "Marcus Voss is pointing at Ana Ruiz", "… at the toolbox" (on the floor or in someone's hand), "… at themselves", or "… over there" for a spot with nothing named on it. An arm pointing across a room doesn't say what it means, which is the test above. SS13 draws an arrow over the target and a picture of it over the pointer; the line does that job here. Unlike other actions (§3), the pointer sees the line too. It shows in the action feed with the rest (§5), led by a pointing hand. A ghost's pointing is told to ghosts only (`observer.md` §3).

Each action's own design doc decides whether it's narrated, by this test, and at which visibility level (§4).

## 3. Wording and names

**Others see a third-person line**: "Marcus Voss injects Ana Ruiz with a syringe." The line names the object, never its hidden contents — what's in the syringe is the same "internals" examine keeps off-limits (`examine.md` §5).

**Names follow examine's identity rule** (`examine.md` §5): the name on a presented ID, otherwise a short visible look — "someone in a red hardsuit", "someone in an engineering jumpsuit". Never a bare "Unknown"; a look tells the onlooker something and keeps disguises working (`combat.md` §6).

**Your own actions show only what you can't see.** Your animation already confirms the routine; what you need is why something didn't work and what came of it:

- **Failures and reasons** — "It won't budge." "You need a free hand." "Your hands are full."
- **Hidden results** — "The light doesn't come on." "Nothing happens."
- **A few handling lines, though you can see them happen** (owner, 2026-12-27) — what goes in or out of a device's slots or into a trash bag, a pill swallowed, a welder refilled, what a dispenser pours: "You put the ID card in."

**A refusal you have to notice shows in the action feed at the top of your screen** (§5), marked in amber, not as a chip over your own head, where it was missed (owner play, 2026-12-16).

**Failure text is private.** Onlookers never get a line for someone else's failure. They get the world's own feedback — a door's denied buzz, a locker that stays shut. A line saying "X tries the door; it doesn't open" would reveal that X lacks access, which examine keeps private (`examine.md` §5).

## 4. Who perceives it

**Three visibility levels.** Each narrated action has one; its own design doc picks it.

| Level | Who sees the line | Typical actions |
|---|---|---|
| Public | Anyone with line of sight (`comms.md` §3 rule) | Switches, consoles, attacks, restraining |
| Close | Only those within a tile or two | Slipping something into a drink, planting a charge, quiet tool work |
| Target-only | Only the person it's done to | Being looked over up close (`examine.md` §4), a blind reach into your pocket (`examine.md` §5) |

**Behind a shut door every action is target-only.** Nobody sees what someone does inside a locker (`inventory-storage.md` §8) or in a disposal pipe, and the line would name them and give a hiding place away.

**There is no fully silent level.** Someone standing right beside you always has a chance to notice. That's SS13's balance: stealth comes from choosing where and when, not from a mechanic that hides you outright.

**Sounds reach past sight.** A loud or distinctive action — something breaking, a gunshot, a door bolting, a struggle — also gives a **sound line** to those who can hear it but can't see it: "You hear glass shatter." It uses the same hearing range as speech (`comms.md` §3), and it shows toward the sound's rough direction, not on the hidden source. What you can see you can examine; what you can hear you know about.

## 5. Where it renders

**One small stack at the top centre of the screen, like a list of alerts** (owner, 2026-12-27). Bubbles over heads are only for what characters say and emote (`comms.md` §3–§4), so a bubble always means someone is talking. SS13 kept all of this in its side chat and SS14 pops it up over the actor; the first version here did as SS14 does, and the lines competed with speech over the same heads. The line names its actor, so it doesn't need to sit on them.

- **Newest on top, at most five, each for about five seconds.** The same line again from the same person is counted ("×3") instead of repeated; two people who look alike stay two lines.
- **The left edge and icon say what the line is to you:** quiet for what others do around you, what came of your own action and what your body feels, pink for what someone does to you, red when that is hostile or when a shock or a closing door hurts you (owner, 2026-12-27; /tg/ prints both as `userdanger`), amber for why something you tried didn't work. When the stack is full, the oldest quiet line goes first and a refusal last.
- **It moves down while a station announcement shows** (`comms.md` §8), and back up when the banner goes, so neither covers the other.

A sound line sits at the edge of the view toward the sound.

## 6. History

**Every line you got is in the chat window too** (owner, 2026-12-27: "all of that needs to be viewable on the chat window too, that's how SS13 worked"), refusals included: in the column at the right edge when you open it, and in the Escape menu's Chat tab for longer reading (`comms.md` §7). The column has an **Action** filter, on by default. A new line never flashes up in the closed column, not even one set to always show, since the stack at the top already shows it. The open column keeps only the newest few beside the talk, so a busy room can't push the talk out of it; the shorter the player drags the panel, the fewer, down to none in the smallest. The Chat tab has them all. The record is where investigation happens — "who took the disk, and when?" Lines you didn't perceive are never backfilled, the same rule comms applies to whispers.

## 7. Worked examples

**A — Flicking a light switch in a busy room:**

| Step | What happens | Who sees what |
|---|---|---|
| 1 | Marcus flicks a switch; the light comes on | Others in sight: "Marcus Voss flicks the light switch" (public). Marcus: nothing — he saw it work |
| 2 | The room has no power; Marcus flicks it again | Marcus: "The light doesn't come on." Others: the same public line; the dark room says the rest |

**B — A quiet pocket reach:**

| Step | What happens | Who sees what |
|---|---|---|
| 1 | A traitor reaches blind into a conscious officer's pocket via Search (`examine.md` §5) | The officer: a target-only warning. A crew member standing beside them: nothing — the reach itself is target-only |
| 2 | The traitor pulls out the ID card and pockets it | The take is an action on a person: a close line for anyone within a tile or two; logged for the officer |
| 3 | Later, the officer reads back through the chat window | The warning and the take are there, with the traitor named by ID or look |

**C — Nuke ops at the vault door:**

| Step | What happens | Who sees what |
|---|---|---|
| 1 | An operative plants a breaching charge (`explosives-destruction.md` §6) | Crew within a tile or two: "someone in a red hardsuit plants something on the door" (close) |
| 2 | The charge blows | Crew in sight see the blast. Crew down the corridor, out of sight: "You hear an explosion" toward its direction |

## 8. Integration notes

| Element | Touches existing / needed system |
|---|---|
| Names and the look descriptor | `examine.md` §5 identity rule; `combat.md` §6 disguises |
| Examine cue, blind-take warning | `examine.md` §4–§5 |
| Line of sight, hearing range | `comms.md` §3 |
| Making room for the announcement banner | `comms.md` §8, `main-hud.md` §4 |
| History and filter | `comms.md` §7 |
| World feedback carrying the rest | `main-hud.md` §1 rule 1 |
| Hidden contents stay hidden | `examine.md` §5 |
| Taking from people | `inventory-storage.md` §9 |
| Charges and blasts | `explosives-destruction.md` §6 |

## 9. Out of scope for this pass

- The exact narrated line, and visibility level, for each action — each action's own design doc assigns those by §2's test
- Exact fade timing and distances for the close level and sound lines (balancing, not design)
- Emotes as a player verb (*waves*, *nods*) — bubbles over the head, not action lines: `comms.md` §5a
- Sense loss changing what you perceive: a flash (`health.md` §5a) turning sight lines into sound lines, deafness removing sound lines. Both last seconds, and the lines stay as they are
- Admin or observer views that see every action regardless of visibility (`observer.md`'s territory)
