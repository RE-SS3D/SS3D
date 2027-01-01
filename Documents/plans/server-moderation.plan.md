---
name: Server moderation
overview: "The controls a public server lacks: kick, ban with a reason and a length, unban, a ban list checked at login, and player votes to restart the round or pick the next map."
todos:
  - id: ban-rules
    content: "blind: Permissions/Bans/ (Ban, BanRules, BanStore, BanList), EditMode BanRulesTests and BanStoreTests"
    status: completed
  - id: kick-ban
    content: "blind: PlayerSubSystem.Bans, DisconnectCode.Banned, Moderation, the kick, ban, unban and banlist commands"
    status: completed
  - id: vote-restart
    content: "blind: Votes/ (Ballot, VoteRules, VoteSubSystem), VoteRulesTests, ChatCommands and /vote in chat, the admin's vote command, restart vote end to end, VoteScenarios (rig)"
    status: completed
  - id: vote-map
    content: "blind: map vote, ServerSettingsService.Votes, going back to the old map when the voted one won't start"
    status: completed
  - id: remote-check
    content: "rig: a temporary mppm pair kicks and bans a real second client; keep its screenshots for the film"
    status: pending
  - id: film
    content: "rig: ServerModerationRecording, filmed; for the owner to approve (approved 2026-12-30)"
    status: completed
  - id: docs
    content: "blind: the design docs below, system maps, INDEX, a catalog row; archive this plan once remote-check and film are done"
    status: completed
---

# Server moderation

> Status: in-progress

Builds kick and ban from [admin-tools.md](../design/admin-tools.md) §7, and adds votes, which no design doc has yet. Precedents are /tg/ `ef0a461` (`topic.dm`, `sql_ban_system.dm`, `IsBanned.dm`, `vote.dm`, `restart_vote.dm`, `map_vote.dm`, `config.txt`) and SS14's cvars.

## What exists today

- **Ending a connection with a reason**: `ConnectionNotices.Disconnect` (`Networking/ConnectionNotices.cs:86`). `Kicked` (`:18`) has its wording (`:73`), but no admin can use it. The client shows the reason in CONNECTION LOST (`Launcher/MainMenuSubSystem.cs:712`) with a Retry button. Clients never reconnect by themselves.
- **Login**: `PlayerSubSystem.ProcessAuthorizePlayer` (`Systems/PlayerControl/PlayerSubSystem.cs:234`): player cap, admin token (`:256`), then the player gets their body back (`:317`). The name is whatever the client types. `conn.GetAddress()` gives the address.
- **Leaving**: `ProcessPlayerDisconnect` (`:357`) leaves the body in the world with no owner.
- **Roles**: `PermissionSubSystem`. A plain player has no role record, so the console refuses all their server commands (`CommandsController.cs:106`). They can only vote through chat. Every administrator command that succeeds is already written to the admin log (`LogAdminAction`, `:129`).
- **Chat**: `CommsSubSystem.Ooc.cs` has system lines (`:98`), private notices (`:124`) and one slash command, `/bug`.
- **Rounds**: `RequestRoundEnd` (`Rounds/RoundEnd.cs:70`) takes its own wording. The next map is `ServerSettings.Map`, read when a round starts (`RoundSubSystem.cs:89`). A map that fails to load holds auto-start until an admin acts (`:151`).
- **Safe writes**: temp file + `File.Replace` (`Systems/Settings/PlayerSettingsStore.cs:81`). `LocalStorage.Save` is not crash-safe, so don't use it here.

## Kick and ban

- `kick <name> [reason]`; `ban <name> <length|perm> <reason>`; `unban <name|#id>`; `banlist`. Lengths are `30m`, `12h`, `7d`, `2w`, `perm`. A bare number or a typo is refused, never guessed. `ban` also works on someone who has left.
- **What a ban matches**: the name, compared the way BYOND's `ckey()` does (lowercase letters and digits only, so "Ann_" is "ann"; also the marks on a letter, which are its vowel in many scripts), or the internet address.
- **What it stops**: the same person coming back under the same name, or under another name from the same connection. **What it can't stop**: a new name from a new address. Names are typed, not proven, until [player accounts](../design/player-accounts.md) exist. It can also hit someone innocent: a sibling on the same connection, or a stranger who uses the same name.
- **Address**: kept only with a ban and only while the ban lasts. Not kept when it is private or local, or when another connected player shares it (a server behind a proxy sees one address for everyone). IPv6 is kept as its /64. No admin, client or log line of this feature shows it; `banlist` says "name and address" or "name only". Until the server restarts, it remembers the last address of each name in memory, so someone who just left can be banned.
- **Who**: administrators and up, on anyone of a lower role. Never yourself, never the host. The target's role is the highest of any permission entry whose name compares equal, so banning "ANN" can't get around owner "Ann".
- **At login**: checked after the admin token, before any player object or body. The host is never checked. An administrator gets past a ban, with a warning in the log, but only where admin tokens are enforced (a dedicated server, or one with `admin-tokens.txt`). On a hosted game without that file an admin name proves nothing, so the ban holds.
- **What they read**: "You were kicked: spamming." or "You are banned from this server until 2027-01-05 14:00 UTC (6 days left). Reason: spamming. Ban #12." The admin's name is not in it.
- **Afterwards**: the body stays where it was, like after any disconnect. A kicked player may rejoin at once and gets it back. Other players are told nothing. Admins get a line in the Admin channel: "Ann banned Bob for 7 days: spamming."

**The file** is `Data/ServerMeta/bans.jsonl`, one ban per line. Only bans in force are in it; the server log is the lasting record. Banning again replaces the old ban.
- Saving writes a temp file, flushes it, then swaps it in and keeps the last good one as `bans.jsonl.bak`. If saving fails, the ban holds until the server restarts, and the admin is told so.
- One bad line loses one ban. If no line can be read, or the file is gone while the backup exists, the backup is used. The bad file is copied to `bans.broken-<time>.jsonl` before anything overwrites it. Either way the server stays open, writes an error to the log at boot, and tells each admin who joins. A ban with no name and no address matches nobody, so a bad file can't lock everyone out.

## Votes

- Players type in chat: `/vote restart`, `/vote map`, `/vote yes`, `/vote no`, `/vote 2`, or `/vote` to see what is running. Admins have a console command for the rest: `vote cancel`, `vote off`, `vote on` (off lasts until the server restarts).
- One at a time, 60 seconds, one vote each, which you can change. 10 minutes from one start to the next; administrators skip that wait. Anyone logged in can start one (not the Restricted role), and everyone connected votes, ghosts and lobby included. Only votes of players still connected at the end count, so rejoining under new names adds nothing.
- **Restart**: only in a running round. Passes when more than half of everyone connected says yes, so someone who doesn't vote counts as no. If an administrator is online, a passed vote restarts nothing: everyone is told it is up to the admins. Otherwise the round ends the normal way, with its summary: "The players voted to restart." If the round ends first, the vote is dropped.
- **Next map**: the official stations, when there are at least two. Most votes wins; a tie keeps the current map if it is among the tied, else it is random. No votes, no change. One decided map vote per round. It sets the Map setting for the next start, and an admin can still change it.
- **A voted map that won't start** goes back to the map before it and auto-start carries on. Otherwise players could leave an unattended server stuck.
- **What people see**: system lines in OOC at the start, at 15 seconds left, and with the result. No panel. No votes on the `-sandbox` server, as [sandbox-server.md](../design/sandbox-server.md) §6 and §10 say.

## Changes, file by file

**No protocol bump.** `Banned` is a new value in a byte that is already sent; an older client reads "Connection to the server was lost." No new broadcast, no component on the hub prefab, no new `ServerSettings` field (that would be a break). `Version-Bump: minor`.

New, under `Assets/Scripts/SS3D/`:
- `Permissions/Bans/Ban.cs` (data), `BanRules.cs` (pure: name and address keys, lengths, who may act on whom, wording), `BanStore.cs` (reads and writes the file, path in the constructor), `BanList.cs` (the list, a clock, last addresses, `Problem`). In this folder because PlayerControl and Admin both need them, and `SystemsFolderCycleTests` allows no new folder pairs.
- `Systems/PlayerControl/PlayerSubSystem.Bans.cs`: owns the `BanList`, loads it, checks a login. An editor-only seam swaps in another file, so tests and films never touch the real one.
- `Systems/Admin/Moderation.cs` (static, no state): kick, ban and unban on the server, and the Admin channel line.
- `Systems/IngameConsoleSystem/Commands/`: `KickCommand`, `BanCommand`, `UnbanCommand`, `BanListCommand`, `VoteCommand`. All server commands for administrators. The name is `P.Text(...).Suggest(CommandValues.Players)`, not `P.Target()`, which needs a body.
- `Systems/Comms/ChatCommands.cs`: `IChatCommand` and the lookup of registered ones (decision 16). Comms must not use Votes, so Votes registers itself.
- `Systems/Votes/Ballot.cs` and `VoteRules.cs` (pure), `VoteSubSystem.cs` (not networked; only acts on the server; clears its vote when the session ends; own `OocRateLimiter`).
- `Systems/Rounds/ServerSettingsService.Votes.cs`: `ServerSetVotedMap`, `RoundStartedOn` and `DropVotedMap`, all behind `RefuseOnClient()`, over `VotedMap.cs` (pure): the vote's pick until a round starts on it or an admin saves settings. The class becomes `partial`.

Hooks in existing files:
- `ConnectionNotices.cs`: `Banned = 6` and its case in `Describe`. `SystemsBootstrap.cs:129`: one line for `VoteSubSystem`.
- `PlayerSubSystem.cs`: load in `OnStartServer` (`:51`); the check after the admin token block (`:256`).
- `CommsSubSystem.Ooc.cs`: one line before `CanPost` (`:145`), so voting works while OOC is muted; one in `OnServerReceiveOocHistoryRequest` (`:198`) for a ban list problem. **The class is at 896 of 900 lines: three at most.**
- `LocalSpeechBubbleController.cs:290` and `TypingReporter.cs:68`: ask `ChatCommands` as well as `/bug`, so `/vote yes` typed in the say box isn't spoken aloud.
- `RoundSubSystem.cs`: `RoundStartedOn` once the station is ready; `SetAutoStartHeld(!SettingsService.DropVotedMap(_stationName.Value), …)` when it fails. The class is over the cap and may not grow.

Design docs: admin-tools §2, §7, §9D, §10 (as built, and what a ban can't stop); networking §5 (banned players can't connect); persistence-save §5 (what the ban file keeps); round-config §7 (votes; the map vote decides until map pools exist); round-end §2 (players can vote to restart); comms §5 (`/vote`).

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | A ban matches name or address | tg | `sql_ban_system.dm`: key, IP and/or CID; SS14 bans the IP by default |
| 2 | A shared or private address is not kept | adaptation | /tg/ lets the admin choose; here nobody sees addresses |
| 3 | Reason and length required for a ban, reason optional for a kick | tg | `sql_ban_system.dm`; `boot2` takes no reason |
| 4 | Not on an equal role, even for an owner | brief | /tg/ lets its full-rights rank act on equals |
| 5 | No admin name in what the player reads | adaptation | /tg/ names them; here names aren't proven and it invites grudges |
| 6 | Only admins are told; the body stays; a kick allows rejoining | tg | `boot2`: `message_admins`, deletes only the client; networking.md §2 |
| 7 | Administrators get past a ban once their token is checked | tg | `IsBanned.dm` |
| 8 | A broken list leaves the server open, and admins are told | tg | `IsBanned.dm` when its database is down |
| 9 | Ended bans leave the file | adaptation | /tg/ keeps them; this way the address goes too |
| 10 | 60 s, 10 min apart, one vote each, changeable; ghosts and lobby vote | tg | `VOTE_PERIOD`, `VOTE_DELAY`; `NO_DEAD_VOTE` is off |
| 11 | Not voting counts as no; more than half must say yes | tg | `restart_vote.dm`. /tg/ leaves out idle players; we can't detect them yet |
| 12 | An admin online means no automatic restart | tg | `restart_vote.dm`; SS14 does the same |
| 13 | Players may start votes by default (owner, 2026-12-30) | adaptation | /tg/ ships with both off for players |
| 14 | A restart keeps a voted map | adaptation | /tg/ undoes it; keeping what people chose is less surprising |
| 15 | `/vote` in chat, no panel | scope | the console refuses plain players; a panel needs new messages |
| 16 | A slash word registers through `SceneRegistry<IChatCommand>`, not a `[ProcessScoped]` table | code rule | `Tools/ci/growth_check.py` lets no new process-wide static in |
| 17 | The ban file opens with a header line holding the next ban's number | adaptation | numbers aren't used twice after an unban, and an empty list can be told from a file that lost its contents |
| 18 | The backup is a copy of the list as last saved, not the version before it | privacy | otherwise a lifted ban's address lives on in `bans.jsonl.bak` |
| 19 | Loading writes nothing; ended bans leave the file at the next login or command that looks | safety | a server that only starts and stops can't damage its list |
| 20 | Votes start off with `-sandbox`, and `vote on` turns them on there too | simplest | one switch instead of a separate refusal |
| 21 | Votes have their own section, round-config §7a | docs | §7 is map rotation, and the restart vote isn't part of it |
| 22 | No second-client check in this pass; scene 3 is staged and says so | brief | stays open as `remote-check` |

## Tests

- **`BanRulesTests`**: who may act on whom for every pair of roles, self, host; "ANN" against owner "Ann"; name keys, symbols-only names included; addresses (IPv4 inside IPv6, /64, private, shared); lengths good and bad; expiry to the second; wording.
- **`BanStoreTests`** (temp folder): round trip; one bad line; all bad uses the backup; missing file; empty entry matches nobody; the broken file is kept; a failed save is reported.
- **`VoteRulesTests`**: changed votes, leavers, half is not enough, ties, no votes, wait, admin skips the wait, roles, round state. **`MainMenuTests`**: one case for `Banned`.
- **`VoteScenarios`** (PlayMode, one): the host as a plain User types `/vote restart` and `/vote yes`; the round ends with that reason. This crosses chat, votes and rounds, which EditMode can't.
- **Second client** (temporary mppm pair, not committed): kick, `wait_disconnect_reason Kicked`, rejoin into the same body, ban, `Banned`, rejoin refused.

## Implementation notes

- **Not checked yet:** a real second client being kicked, banned and refused at login (`remote-check`).
- `/vote` in the say box works in every channel: the server runs it before it looks at the channel or the OOC mute.
- The map vote's line lists every station by name, and a chat line holds 256 characters: past about seven stations it is cut short, while `/vote` alone still answers in full.
- `bans.broken-<time>.jsonl` keeps its addresses until someone deletes it.

## Scenes to film

The recorder runs one host, and a host can't be kicked. So the real kick is shown as stills from the second-client check, and scene 3 stages the dialog and says so in its caption.
1. In the open console: ban a made-up name for 7 days, `banlist`, `unban`; then the console closes on the Admin channel lines, which it covers.
2. The refusals: banning yourself (the host), no length, a typo in the length.
3. What a kicked and a banned player read: the real CONNECTION LOST dialog with the real text, then the stills.
4. A next-map vote from start to result, and the Map setting it changed.
5. A restart vote with an admin online (nothing happens), then as a plain player (the round ends).

## Not here

Vote-kick, custom votes, votes to extend, bans from a job or from chat, warnings and notes, a ban panel, an appeal address, proven identity.

## For the owner

1. Is it fine to keep a banned player's internet address while their ban lasts? Yes (owner, 2026-12-30): without it, a new name is enough to come back.
2. Should players be able to start votes out of the box? Yes (owner, 2026-12-30); an admin can type `vote off`. /tg/ ships with it off.
