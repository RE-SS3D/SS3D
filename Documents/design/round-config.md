# Round Configuration & Gamemode Selection — design document

> Status: active

Decides which gamemode and which map a round runs, who gets to choose, and how much players are told. Lobby's antagonist opt-in (`lobby.md` §4) and the round's length and end (`round-end.md` §2) both read from what this doc configures. Same session/meta carve-out as lobby (§1 there): no world yet, so the test is native-vs-leftover, not diegetic-vs-panel.

## 1. Design philosophy

**The native-vs-leftover test applies again, to a different screen.** Lobby's job-select redesign targeted the player-facing BYOND browser panel. This doc targets its sibling: the admin-facing config screen. Same artifact, same fix — the same visual system as the rest of this project applied to a real settings surface, not a checkbox-laden webpage.

**Start with an admin's choice, grow into a draw.** A full SS13-style config — weighted pools of gamemodes and maps, each gated by player count, drawn at random — only earns its complexity once a server has several antagonist modes and several maps to choose between. This pass has one antagonist mode and few maps. So the first pass is direct: an admin picks. The weighted pool (§7) is the later pass, and the screen is shaped so it can grow into one.

**Secrecy is a feature this doc preserves, not an artifact it fixes.** "You don't know the round's real gamemode" isn't a BYOND limitation — it's a deliberate design choice that holds up independent of engine. What this doc commits to is that the secrecy is real: when the mode is secret, the server never tells a client which mode it is (§4).

## 2. What an admin configures

A **Server Settings** screen, open to Administrators (`admin-tools.md` §2), holds the settings that shape a round. They persist across rounds and server restarts as server meta (`persistence-save.md` §4): gamemode, map, player cap and latejoin included (owner, 2026-12-23).

- **Gamemode** — one of:
  - **Secret** — the server picks among the enabled antagonist modes, and players are told only "Secret".
  - **Extended** — no antagonists; a quiet station round.
  - **A named mode** (e.g. Nuclear Emergency) — that mode, announced openly.
- **Map** — which station the next round loads.
- **Round length** — the time limit for a round (`round-end.md` §2). Only an evacuation that has already been called can run past it, by minutes. A server setting, the same for every mode in this pass; a gamemode may override it in a later pass.
- **Round start** — whether rounds start on their own, how many players must be connected before the countdown runs, and how long it is (`lobby.md` §7).
- **Minimum operatives** — the fewest operatives a Nuclear Operatives round will run with (§3).
- **Player cap** — how many players can be connected at once (`networking.md` §5).
- **Latejoin** — on or off (`lobby.md` §7).
- **OOC chat** — on by default; an admin can mute global OOC mid-round, without a restart (`comms.md` §7). LOOC, dead chat and admin messages are unaffected.
- **Automatic evacuation** — the share of the crew left alive at which the emergency shuttle is called on its own, unrecallable (`round-end.md` §3); off is allowed. On by default, unlike /tg/ (`code/controllers/subsystem/shuttle.dm`, where the server's config has to ask for it): our crews are smaller, and without heads nobody else may be able to call.
- **Respawn** — off by default; when on, a ghost may latejoin as a new character after a cooldown (`death-cloning-respawn.md` §6).
- **Random events** — on or off, how often they come, and which events are enabled (§8).
- **Server name and message of the day** — what players see about the server (`lobby.md` §2). Unlike the rest, these can be edited at any time, since they don't shape a round.

## 3. Choosing the mode at round start

The mode is settled **as the lobby countdown ends**, before job resolution (`lobby.md` §5):

- **Secret** draws one of the enabled antagonist modes. It also needs **enough ready players** for the mode, a separate minimum from the opt-ins. With too few, the round runs as Extended and admins get the same notice as below. A mode an admin names directly skips this check: the admin chose it.
- The mode then picks its antagonists **only from players who opted into its roles** (`lobby.md` §4, `antagonist-content.md` §2).
- **Not enough opt-ins → Extended.** Every antagonist mode has a minimum (Nuclear Operatives needs enough operatives to be a team). If the opted-in players fall short, the round runs as Extended instead, and admins get a notice saying so. It's never a silent substitution, and it never forces an antagonist role on someone who didn't opt in.

## 4. Secrecy

**Secret stays secret.** If the admin chose Secret, every player-facing surface — the lobby, the Server Info tab, the round itself — says "Secret" until the round-end reveal (`round-end.md` §4). The real mode stays on the server.

**A named mode is public by choice.** If an admin picks Nuclear Emergency directly, players see it. That's the admin deciding to announce it, not a leak.

**Secret means little with one mode.** While Nuclear Operatives is the only antagonist mode, Secret can only become Nuclear Operatives (or Extended, §3). The secrecy becomes real as more modes are added; the rule is stated now so it's already right when they are.

## 5. The settings screen

The settings from §2 shown as plain, editable fields in the project's visual language. A **round history** — the last N rounds' mode, map, and whether §3 fell back to Extended — sits alongside, so an admin can see what has actually been running.

**A map has to fit the mode.** Before a round can start, the chosen map is checked against the chosen mode — every job has somewhere to spawn, and the mode's own needs are on the map (Nuclear Operatives needs a nuke, a disk and an operative spawn). A failing check blocks the start and says what's missing (`creative-mode.md` §8), rather than a round failing halfway through starting.

**A failing map can still be opened to fix it.** Editing happens inside a running round, so a map saved without its spawns would otherwise be stuck. When the check fails, an admin can choose to open the map anyway. The round runs as Extended, for repairing the map (owner, 2026-11-10).

## 6. What this doesn't decide

- **Which specific crew member becomes which antag** within a chosen gamemode — that's the mode's own business, designed in `antagonist-content.md` §2.
- **Round end conditions** — `round-end.md` §2.

## 7. Later pass: weighted pools

Once there are several antagonist modes and several maps, Secret grows into a draw:

- **A pool** per kind (gamemodes, maps): enabled entries, each with a relative weight and preconditions — chiefly a min/max connected-player range.
- **The draw** happens as the countdown ends, against the **live** player count, so players leaving during the lobby are accounted for.
- **Fallback** to Extended when no entry's preconditions hold, logged for admins like §3's fallback.
- **The map vote** (§7a) feeds the weights rather than binding them.

Nothing in §2–§5 has to change shape for this; Secret just draws from a weighted pool instead of from every enabled mode equally.

## 7a. Player votes

A server with no admin on still needs a way out of a dead round, and players like a say in where they go next. So players can vote, as on /tg/station: one vote at a time, a minute long, one vote each, which can be changed until it closes. It runs in chat (`comms.md` §5): `/vote restart`, `/vote map`, then `/vote yes`, `/vote no` or a number.

- **Who** — any connected player starts one, except the Restricted role (`admin-tools.md` §2), and everyone connected votes: ghosts and the lobby included. Ten minutes pass from one start to the next; an administrator needn't wait. Only the votes of players still connected at the end count.
- **Restart the round** — only while a round runs. More than half of everyone connected must say yes, so not voting counts as no. **While an administrator is online a passed vote restarts nothing**: everyone is told it is up to them. Otherwise the round ends as any other does (`round-end.md` §2), so in Nuclear Emergency it still names a winner.
- **The next map** — among the official stations, once a round. Most votes wins; a tie keeps the current map if it is among the tied, else it is chance; with no votes nothing changes. Until there are pools (§7) the winner simply becomes the next round's map, and an admin can still change it. If it can't start a round, the server goes back to the map before it, unless an admin has saved settings since: then it is their choice. Another map's failed start doesn't cost it its try. In the last round before the server restarts, and until it has gone down, there is no map vote: the map setting doesn't outlive a restart yet (§2), so the pick would be lost. A lobby whose countdown was cancelled may still vote, as another round follows.
- **Admins** can cancel a running vote and turn votes off. They are on by default (/tg/ leaves both off until the server's config asks for them). The sandbox server has none (`sandbox-server.md` §6).

A vote to remove a player isn't one of them (`admin-tools.md` §11).

## 8. Random station events

A quiet round still needs things to go wrong. With no antagonist, or one lying low, Engineering has nothing to fix and nobody has a reason to cross the station. So the server runs a small **event scheduler** in every round, whatever the gamemode: every few minutes it picks one minor event and fires it somewhere on the station.

**How it picks.** Once the opening minutes of a shift are over, the scheduler waits a random gap between a minimum and a maximum, then draws one event from the enabled set and sets the next gap. Each event carries:

- a **weight** — how likely it is to be drawn against the others;
- a **cap** — how many times it can happen in one round;
- a **minimum crew** — the number of connected players it needs, so a small server isn't buried in work nobody is there to do.

An event that has hit its cap, or needs more crew than are on, sits out the draw.

**The first set** follows SS13's minor events and reuses systems the station already has; nothing here is a new mechanic:

| Event | What happens | Who it's for | Announced? |
|---|---|---|---|
| **Grid check** | Every APC on the station switches off for a few minutes (`electricity.md` §4): lights die and machines stop, and each comes back when the check ends or sooner if someone turns its APC back on by hand | Engineering, and everyone working in the dark | Yes — a station announcement as it starts (`comms.md` §8) |
| **Space dust** | A piece of space debris strikes the hull and leaves a small breach (`explosives-destruction.md` §4); the room vents until it's patched | Engineering, and whoever is caught in that room | No — the breach and the room's air alarm are the tell (`atmospherics.md` §4) |
| **Scrubber overflow** | The scrubbers in a few rooms back up and spill a tide of harmless froth across the floor: slippery puddles until they're mopped (`cleaning.md` §2–§3) | The Janitor, and anyone who runs through | Yes — a short announcement about a backpressure surge in the scrubber network |

**Announcing follows SS13.** Each event decides for itself whether it's announced: something Central Command runs or would see coming, like a grid check, gets a warning; something small that just happens, like a speck of space dust, is found by the crew. An announcement never names more than the crew could act on.

**Admin control.** Random events are a §2 setting: on or off, the minimum and maximum gap, and each event switched on or off. An admin can also fire any event by hand mid-round (`admin-tools.md` §5). Events fire under any gamemode, Extended included; Extended is where they matter most.

## 9. Integration notes

| Element | Touches existing / needed system |
|---|---|
| Antagonist roles on offer | `lobby.md` §4 — the enabled modes' roles |
| Antagonist assignment and minimums | `antagonist-content.md` §2 |
| Round length | `round-end.md` §2 |
| Mode reveal | `round-end.md` §4 |
| Settings persistence | `persistence-save.md` §4 |
| Who may change settings, and the log of changes | `admin-tools.md` §1, §2 |
| Map-fits-mode check | `creative-mode.md` §8 |
| OOC mute | `comms.md` §7 |
| Random events | `electricity.md` §4, `atmospherics.md` §4, §8, `explosives-destruction.md` §4, `comms.md` §8 |
| Automatic evacuation threshold | `round-end.md` §3 |

## 10. Worked examples

**A — Secret round:**

| Step | What happens | Round config state |
|---|---|---|
| 1 | Admin leaves the gamemode on Secret | Lobby and Server Info show "Secret" |
| 2 | Countdown ends; Nuclear Operatives is drawn | Stored on the server only |
| 3 | Five players opted into Nuclear Operative — above the minimum | The mode picks its squad from those five |
| 4 | The round ends | The summary reveals "Nuclear Operatives" for the first time (`round-end.md` §4) |

**B — Too few opt-ins:**

| Step | What happens | Round config state |
|---|---|---|
| 1 | Secret draws Nuclear Operatives, but only one player opted in | Below the mode's minimum |
| 2 | The round falls back | Runs as Extended; admins get a notice; nobody is forced into a role |

**C — Map doesn't fit:**

| Step | What happens | Round config state |
|---|---|---|
| 1 | Admin picks Nuclear Emergency on a map with no disk | The start is blocked with "this map has no nuke disk" |
| 2 | Admin picks a different map, or Extended | The check passes; the countdown can run |

## 11. Out of scope for this pass

- Weighted pools and preconditions, and the map vote (§7a) feeding their weights (§7)
- Dynamic/threat-budget-style meta-gamemodes
- Random events beyond the first three (§8), and events that bring in creatures, antagonists or new hazards
- The default event gap, weights, caps and crew minimums (a balancing decision)
- Per-gamemode round length
- The exact antagonist minimums and ratios (a balancing decision)
- The full admin toolkit — `admin-tools.md`
