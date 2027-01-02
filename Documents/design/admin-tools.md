# Admin Tools — design document

> Status: active

Resolves a gap six other docs have all been carving out space for without ever designing: `pda.md` §10 leaves admin help to this doc; `lobby.md` §5/§11 defers "an admin/host override" of resolution; `objectives.md` §12 defers "admin override of an objective's state"; `observer.md` §9 defers "admin/staff observer tooling (godmode, jump-to-player, stealth observation)"; `round-end.md` §2 already specifies "an admin ends it" as always available but not how; `persistence-save.md` §5/§6/§11 defers the moderation workflow and the recovery-override surface. `round-config.md` keeps only the settings screen and leaves the rest of the toolkit here. This doc is that toolkit.

## 1. Design philosophy

**This is explicitly out-of-fiction, like two other surfaces already are.** Lobby's job browser and the Map Editor's palette each earned a carve-out from "everything maps to something physical" because they're meta/administrative contexts, not in-fiction gameplay (`lobby.md` §1, `creative-mode.md` §1). Admin tools are the third. An admin toggling invulnerability or teleporting to a player doesn't need a diegetic justification any more than a lobby dropdown does — confining this exemption to these three surfaces is what keeps it from spreading into ordinary play.

**Detectable, not prevented — turned toward the admins themselves.** Every other doc in this project gives crew real, inspectable evidence instead of a hidden mechanism: id/access's per-device auth log, the AI's law audit trail, round config's draw history, persistence's round-history log. This doc runs the identical discipline on a different population. **Every admin action** — a kick, a teleport, a spawned item, a forced round start, a changed server setting — writes a real, timestamped line to this doc's own log: who, what, to whom, when. Permission *checks* aren't logged; actions are. The admin panel's log holds the current round only, capped at 2,000 lines, so it stays quick to browse; the server log's line for each action is the permanent record. Not because admins are suspects, but because "power is real and its use is logged" is the same bargain this project has made everywhere else, just extended above the simulation instead of inside it.

**Reuse the existing frameworks; this doc only fills the specific gaps.** Stealth observation is observer's ghost framework (`observer.md` §2–§3) plus one added privilege, not a second camera system. Ahelp is one more conversation in the chat a player already uses (`comms.md` §7), addressed to the admins. A permission tier is the same named, checkable, cumulative credential shape id/access already uses for crew (`id-access.md` §4–§5) — just a separate rail, because admin authority has nothing to do with a character's in-fiction job.

**World-intervention actions bypass the simulation on purpose — that's not a contradiction of "physical, not RNG."** That rule governs how the simulated world resolves outcomes for players. An admin teleport or heal is a deliberate, logged escape hatch sitting above the simulation, not a simulated event pretending to be one. The two rules govern different layers and don't conflict.

## 2. Permission tiers

A named, tiered role, entirely separate from the in-fiction ID/access rail (`id-access.md` §4) — a Captain player isn't automatically an Administrator, and an Administrator's character carries no special in-fiction access because of it. Two different rails.

| Role | Can do |
|---|---|
| **Restricted** | Play, with limits an admin has placed on them short of a ban (for example no OOC, no antagonist roles) |
| **User** | An ordinary player — the default for anyone who connects |
| **Administrator** | Answer ahelp (§3), mute, kick, ban, observe (§4), world intervention (§5), round controls and overrides (§6), and the server settings screen (`round-config.md` §2) |
| **ServerOwner** | Everything an Administrator can, plus granting and revoking other players' roles |

**An admin name needs its token.** On a dedicated server, joining under an admin's name also takes the token the server's owner set for that name, so nobody becomes an admin by typing the name.

**Strictly cumulative** — each role can do everything the role above it in the table can. A separate Moderator role between User and Administrator (ahelp and mutes without bans or world intervention) is out of scope for this pass (§11).

## 3. Ahelp — a conversation with the admins

A player who needs help opens the **Admin help** channel in the Chat tab — the same chat surface they already use in the lobby and in the round (`comms.md` §7). It's **two-way**: the player writes, an admin answers, and both see the thread. Admins also have their own admin-only channel for talking among themselves.

- Writing to Admin help starts or continues a ticket thread — the same compose/read interaction as any other chat, no new UI grammar.
- Any on-duty Administrator sees the open queue; **claiming a ticket assigns it**, so two admins don't answer past each other.
- The full thread — player's message, replies, who claimed it, when it closed — is retained as the ticket's own permanent record, same "real, inspectable data, never summarized away" instinct as every other log in this project.
- **An admin can write to a player first** (2026-12-01): the message reaches that one player, stays on their screen until they dismiss it and plays the admin-help sound, and the other admins see a copy. The player's answer goes to Admin help like any other.
- The admin-help sound also plays for admins when a player writes to Admin help, with no cooldown: a player spamming the admins is a moderation problem, not something to design around.

## 4. Stealth observation — observer's framework, one privilege added

An admin entering stealth observation *is* a ghost (`observer.md` §2, §3) — the identical free-flying, invisible, undetectable camera every dead or never-embodied player already gets, not a second spectator system. What's different:

- **Jump-to-player** — every ghost has it now, from the ability bar (`observer.md` §3, 2026-12-07); an admin in stealth observation uses the same jump.
- **Admin Interact** — /tg/'s "AI Interact" for admin ghosts (`isAdminGhostAI`): an ability-bar slot only administrators get. While it is on, a machine screen the admin ghost clicks opens with live controls and its lock skipped, as the AI's does (`HAS_SILICON_ACCESS`); pressing Read ID locks or unlocks the machine for everyone. Off by default, as in /tg/ (owner, 2026-12-20). The server checks the role on every use, and the switch and every control pressed go to the §1 log.
- **Omniscient examine** — the variant `examine.md` §11 flagged and left unclaimed ("any admin/observer-only omniscient examine variant... not this doc's"). An admin in stealth observation examines any character or object for its full underlying state — the same content categories `examine.md` §7's table already defines per target type, just without that doc's §5 "always the public tier" restriction, because an admin isn't a crew member subject to the fiction.
- **Godmode**, for the rarer case an admin possesses a body directly (testing, demonstration) rather than staying a ghost — invulnerability and unlimited resources on that body, logged the same as every other action here.

## 5. World intervention

Teleport (to a player or a coordinate), spawn an item, a person, a creature or a one-off piece of furniture such as a janicart (beside the admin, never behind a wall), take control of a body, turn a player into another kind of body, heal or damage a character, kill, gib or dust any body, a person's, a creature's or a bot's (`health.md` §4; each leaves its own remains: a person's limbs and organs, a creature's blood, a machine's parts, or ash), explode one (a gib, and a blast that breaks the walls on the tiles beside it, so one by the hull opens the room to space), freeze/unfreeze — gated at Administrator (§2), a deliberate, logged escape hatch above the normal simulation.

**Playtest tools.** A few narrow interventions earn their place because they unstick a round without ending it: **reassign a player's job**, and **teleport a key object** (the nuke disk back to its vault, say). Same gate, same log line.

**Every intervention writes a real log line** — who, what action, target, timestamp — the same discipline as everything else in this doc. Nothing here is invisible fiat; it's a real action with a real record, same as any legitimate crew action already leaves one elsewhere in this project.

**Bodies.** An Administrator can take control of any living body, spawn any kind, and turn any player, themselves included, into any kind (owner, 2026-12-21).

- **Take control** puts the admin in that body. Whoever was in it becomes a ghost there, as /tg/'s "Assume direct control" (`code/modules/admin/verbs/debug.dm`), and the admin's own body stays behind, empty. It works from their own body or their ghost.
- **Transform** gives the player a new body of the kind picked where the old one stood, and the old one goes, as /tg/ `code/modules/mob/mob_transformation_simple.dm`. What a person carried drops there. A player turned into a person gets their own look and their job's outfit.
- **Spawn** places up to 10 at once.

**The inspector** is where an Administrator reaches all of this for one thing at once. It is /tg/station's View Variables and player panel folded into one surface. Hold Ctrl+Shift and click anything in the world: a character, an item, a container, a door or a floor tile. A panel opens beside the mouse with three parts:

- **Overview:** that kind of thing's own controls. For a character: name, job, health, heal, gib, explode, dust, freeze and their outfit. For a container: its contents, adding and removing. For a door: open, bolts, weld and access. For a gas canister: the temperature and pressure of its gas. For an SMES: its charge, and its input and output switches and rates. For a creature or a bot: its health, kill, gib, explode and dust, taking control of it and turning it into something else. For a tile: its layers, its air and its area, and what to spawn on it.
- **All fields:** every field of every part of it. All can be read, but only those a system marks safe to change can be edited, so an edit always runs the real game logic and can never leave the thing half-changed. /tg/'s View Variables lets an admin set any variable raw, and this is a deliberate narrowing of it. Values are clamped to sane bounds, a clamped subset of View Variables: an airlock's auto-close delay 0.5–60 s, a machine's power draw 0–1,000 kW, an item's stack from 1 to that item's maximum.
- **Log:** what admins did to that thing, each line undoable where the change can be put back. Undo works as a stack per row: the newest change still in effect is undone first. There is one shared log, so any admin may undo another admin's change.

A row lists what else is under the mouse (the item, what holds it, the tile), so a pile needs no picker first. Renaming a character changes the character, not their ID card, as in /tg/. It is the omniscient examine of §4 for an admin who isn't observing, and every edit, action and undo is a §1 log line like any other.

## 6. Round & objective override

**Round controls**, available from the lobby and during a round:

- **Start / force start** — begin the round now, skipping the countdown (`lobby.md` §7).
- **Hold** — pause the countdown, waiting for someone. It lapses after 5 minutes with no admin online
  (`lobby.md` §7); so does a held summary.
- **Extend** — add time to the running round's timer (`round-end.md` §2).
- **Cancel** — stop a countdown that's running.
- **Evacuation** — call or recall the shuttle, or skip a countdown so it docks or leaves now
  (`round-end.md` §3). An admin's call also works in a round's first minutes, when the crew's is refused.
  An automatic call can't be recalled by an admin either; ending the round is the way out. SS14 gives
  admins the same controls (`dockemergencyshuttle`, `launchemergencyshuttle`).
- **End round** — `round-end.md` §2's "an admin ends it"; the reveal and summary still run.
- **Hold / release the summary** — keep the end-of-round summary up while people talk, then let the return to the lobby go on.
- **Force end** — go back to the lobby now, skipping the summary.
- **Restart the server** — a fresh server process, for a bug that stays from round to round. Either **after this round**, which
  plays out as usual with the notice a scheduled restart gives (`round-end.md` §6), or **now**: everyone is warned 15 seconds
  ahead, by announcement and in OOC, then the round is lost, though unsaved map edits are kept. Now works whatever the round is
  doing and skips its end, since a stuck round may be what is broken. In the lobby it takes a second click, asked again after
  leaving the settings; the console's `restartserver now` doesn't ask. Either can be called off, and if the round's start is
  cancelled or fails, the restart after it is dropped too. The map and round settings start over, as at any restart
  (`round-config.md` §2), and players are told if that costs them a map they voted for (§7a there). Offered only on a server that
  something starts again; anywhere else it would just end the game. /tg/'s admins have
  "Reboot World"; waiting for the round is ours, since /tg/ starts a fresh world after every round anyway.
- **Start to fix a map** — start on a map that fails its mode's check (`creative-mode.md` §8), as Extended, so an admin can get in and repair it.

**Other overrides** other docs defined the effect of but left open:

- **Place a player** — put a specific player into a specific job (`lobby.md` §5).
- **Objective-state override** — `objectives.md` §12's flagged manual correction of a pending/complete/failed record, for the rare bug or edge case that needs it.

None of these invent new round or objective logic — they're the identical state transitions those docs already defined, just given a real trigger and a log line here.

**Server presentation.** Administrators also edit what players see about the server: its name and the message of the day (`lobby.md` §2).

## 7. Moderation — kick, mute, ban, notes

`persistence-save.md` §5 already commits moderation notes and bans to disk as player meta; this doc is the workflow that writes them.

- **Mute** — silences a player's comms output (`comms.md`) for a duration, logged.
- **Kick** — disconnects the current session, with a reason the player reads; no persistent record beyond the log line. They may rejoin at once, into the same character.
- **Ban** — kicks and blocks reconnection, for a time or for good. A reason and a length are required: the player reads both when they are turned away, with the ban's number and never the admin's name. It works on someone who has already left.
- **Notes** — a plain, timestamped remark attached to a player's record, visible to Administrators, never player-facing.

**Names at the door.** A login with no name to read is refused, since nobody could be told who that is; letters that show nothing count as none. So is one whose name is an admin's but for capitals and symbols, unless it comes with that admin's token (§2).

**What a ban matches.** The name, ignoring capitals and symbols as BYOND's keys do, or the internet address it last came from. Accents and vowel signs count, as they make another name; what nobody can see doesn't. Where names aren't verified (`player-accounts.md` §3), that stops the same person coming back under the same name, or under a new name from the same connection. It does not stop a new name from a new address, and it can catch someone innocent: a sibling on the same connection, or a stranger who uses the same name.

**The address is personal data.** It is kept only with a ban and only while the ban lasts, never shown to anyone, admins included, and not kept at all when another connected player shares it or when it says nothing about who it is (a home network, a server behind a proxy). A new ban on the same name takes over the address of the one it replaces, unless a newer one is known. Of two connected players whose names are alike, it keeps the address of the one it names.

**Who may act on whom.** An administrator kicks and bans anyone of a lower role: never an equal or a higher one, never themself, never the host. Someone who is connected is judged by their exact name, so a name that only looks like an admin's protects nobody. An administrator who has shown their token (§2) gets past a ban, so a mistake can't lock out the people who would lift it.

**The body stays** where it was, as after any disconnect (`networking.md` §2), for a kick and a ban alike. Other players are told nothing; the other admins are, as on /tg/.

**A damaged ban list never locks the server and never opens it in silence.** What can be read still holds, the server stays open, and every admin who joins is told.

Appeal process, ban-duration conventions, and escalation policy are server policy, not designed here (§11).

## 8. HUD & touchpoints

No new permanent chrome for ordinary players — this entire doc is admin-facing.

- The admin toolkit itself is a real, deliberately-designed panel, the same out-of-fiction carve-out lobby's job browser and the Map Editor's palette already claim (`lobby.md` §1, `creative-mode.md` §1) — not diegetic, and not apologizing for it.
- The Admin help channel in the Chat tab (§3) is the only player-facing footprint. Once the PDA exists, it can mirror it as a tab (`pda.md`).
- Stealth observation reuses observer's existing camera and UI wholesale (`observer.md` §3) — no separate admin-camera interface to build.
- The F12 console opens for anyone, because a few of its commands are for everyone (`help`, `quit`, `reconnect`). It suggests only the commands your role can run, as /tg/ hands the admin verbs to admins alone (`add_admin_verbs`), and the server checks the role again. Which character a player is shows beside their ckey only from Administrator up: to anyone else it would give people away.

## 9. Worked examples

**A — Ahelp ticket claimed and resolved:**

| Step | What happens | Admin-tools state |
|---|---|---|
| 1 | A player opens Admin help in the Chat tab and describes a stuck interaction | Ticket enters the open queue |
| 2 | An on-duty Administrator claims it | Ticket assigned; no second admin can claim it out from under them |
| 3 | Admin replies, confirms the issue, resolves it in-round | Full thread retained as the ticket's permanent record |

**B — Stealth observation catches a rule violation:**

| Step | What happens | Admin-tools state |
|---|---|---|
| 1 | An admin enters stealth observation, flies to a reported location | Identical ghost camera every player already gets, per `observer.md` §3 |
| 2 | Omniscient examine confirms a player is exploiting an interaction | Full underlying state visible, bypassing examine's normal public-tier restriction |
| 3 | Admin escalates to a mute and a logged note | §7's moderation actions fire; both write real log lines |

**C — Objective-state override after a bug:**

| Step | What happens | Admin-tools state |
|---|---|---|
| 1 | A steal objective's target item is destroyed by an unrelated explosion mid-round, leaving it uncheckable | Objective would otherwise never resolve cleanly |
| 2 | An Administrator manually sets the objective to failed | §6's override fires; `objectives.md` §2's record now holds a real, non-ambiguous state again |
| 3 | Action logs the same as any other admin action | Real, inspectable correction, not a silent database edit |

**D — A banned player comes back under another name:**

| Step | What happens | Admin-tools state |
|---|---|---|
| 1 | An admin bans a player for repeated griefing | Ban keyed to the claimed name and the address, per §7 |
| 2 | They reconnect under another name, from the same connection | Turned away: the address matches |
| 3 | They reconnect under another name, from another address | The ban doesn't catch them: the limitation `persistence-save.md` §5 flags |
| 4 | Admin notes the evasion; real authentication (`player-accounts.md`) is the actual fix, and even that only raises the cost of evasion rather than eliminating it (`player-accounts.md` §5) | Consistent with the rest of this project's honesty about what it hasn't solved yet |

## 10. Integration notes

| Admin-tools element | Touches existing / needed system |
|---|---|
| Permission tiers | Separate rail, same shape as ID/access (`id-access.md` §4–§6) |
| Ahelp channel | The Chat tab (`comms.md` §7) |
| Stealth observation | Observer's ghost framework (`observer.md` §2, §3) |
| Omniscient examine | Flagged and left unclaimed by `examine.md` §5, §7, §11 |
| World intervention logging | Same "real, inspectable data" discipline as `round-config.md` §5, `ai-cyborgs.md` §4 |
| Round controls | `lobby.md` §7, `round-end.md` §2 |
| Server name and MOTD | `lobby.md` §2 |
| Objective-state override | `objectives.md` §12 |
| Moderation notes/bans storage | `persistence-save.md` §5 (player meta layer) |
| Ban reliability caveat | `persistence-save.md` §5's stable-identity limitation, inherited not re-solved |
| Server settings screen | `round-config.md` §2, §5 |
| Votes players start, which an admin can cancel or turn off | `round-config.md` §7a |

## 11. Out of scope for this pass

- **The full admin action roster and exact tier-to-action mapping** beyond §2's representative slice — a content pass, not a design decision.
- **Ban duration conventions, appeal process, and escalation policy** — server policy, not a mechanic.
- **A Moderator role** between User and Administrator (§2).
- **Logging every permission check**, pass or fail — only actions are logged (§1).
- **Vote-kick or other player-driven moderation** — a different, player-facing mechanic, not this doc's territory.
- **Real player authentication** — designed in `player-accounts.md`; this doc inherits the same black-box treatment for it that `persistence-save.md` §5 already established.
- **Server-level operations** (config-file edits, hosting/deployment; an admin's restart is §6) — outside gameplay design scope entirely.
