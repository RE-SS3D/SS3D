---
name: OOC column
overview: Right-edge HUD column for OOC, LOOC, dead chat, admin and system lines; compose tinted by channel; admin OOC mute
todos:
  - id: column-view
    content: "UITK HUD column through ui-shell, fed by existing OOC client events and history replay; channel tag + colour per line; account name for OOC/admin, character + account for LOOC; fade when idle, recall key and hover"
    status: completed
  - id: setting
    content: "Player setting: column always visible (default off)"
    status: completed
  - id: persistent-line
    content: "Persistent line type with dismiss + sound, ready for admin PMs; system notices in neutral grey (bug-report confirmation, round restart)"
    status: completed
  - id: compose-tint
    content: "Compose box takes the destination channel's colour and tag; add OOC/LOOC to Tab cycle per comms.md §5; unbound 'talk OOC' action"
    status: completed
  - id: ooc-mute
    content: "Server Settings toggle: OOC on/off mid-round, persisted with server meta; server refuses OOC while muted with a notice; LOOC, dead chat and admin unaffected"
    status: completed
  - id: docs-sync
    content: "update-system-docs: chat-audio-screens map (drop 'no HUD feed yet'), main-hud map, rounds-lobby map for the setting"
    status: completed
isProject: false
---

# OOC column

Implements `Documents/design/comms.md` §7 (out-of-character column), `Documents/design/main-hud.md` §4 (right-edge zone) and `Documents/design/round-config.md` §2 (OOC mute). Parallel to [2026-11_examine-and-action-feedback.md](../../architecture/2026-11_examine-and-action-feedback.md); shares nothing with it but the visual brief ([examine-feedback-visual-brief.md](../../plans/examine-feedback-visual-brief.md)).

## Starting state

The server side is done ([chat-audio-screens](../../architecture/systems/chat-audio-screens.md)): `CommsSubSystem.Ooc.cs` posts OOC to everyone, Admin to Administrators, LOOC within 10 m, rate-limited, with bounded history replayed on connect. The lobby/Escape Chat tab is the only UI. Admin help and admin PMs did not exist in code (`admin-tools.md` §3); a first pass came with this work (see Deviations).

## Decisions

- **New surface, not the feed.** The column is its own UITK view attached through [ui-shell](../../architecture/systems/ui-shell.md), not a filter on the bottom-left feed, so the in-character feed and scrollback stay clean.
- **Idle-empty by default.** A line shows, then fades after a few seconds; only the small OOC tab stays (see Deviations). A recall key (default-unbound until the input scheme picks one) or hovering the column shows recent history. The "always visible" setting keeps it on.
- **Persistent line type, with admin PMs.** The styled persistent line with dismiss and sound; admin help came with the column and uses it (see Deviations).
- **Mute is server-enforced.** Refuse in `PostOocSystem` while muted, with a system notice to the sender; never a client-side hide.

## Deviations

Built on `feature/ooc-column` (2026-12-01):

- **Dead chat is a new channel** (`OocChannel.Dead`): it didn't exist in code. Ghosts and observers read and write it, admins too, except that it turns off the moment an admin plays a living body; the `deadchat` console command turns it back on for that body only (owner, 2026-12-01; `observer.md` §4), and it keeps no history so a replay can never show the living. A line names the character the ghost joined as (the account for someone who only observed; owner, 2026-12-01). Ghosts can't use LOOC. A ghost's compose box offers DEAD and OOC only.
- **LOOC carries the character** (`OocChatMessage.Character`, protocol 76): the message had no character name.
- **Admins can still post OOC while it's muted**, so they can say why. The mute is the one server rule saved to disk (`SavedServerInfo.oocMuted`); no boolean was saved before.
- **Filters are chips in the column's open panel**, mirrored by four Show/Hide settings rows (Display → Interface). Server notices and an admin's message to you can't be filtered, since comms.md §7 says those can't be missed. The lobby Chat tab stays unfiltered, for longer reading.
- **Recall shows the last 12 lines** without scrolling.
- **A small OOC tab stays on the right edge** (26 × 50 px), the column's one piece of always-on chrome, so hovering can recall an empty column (owner, 2026-12-01). Lines stack upward from a fixed point beside it, so opening the panel never moves the line under the pointer. Only the tab and drawn lines take clicks.
- **A minimal admin help came with the column** (owner, 2026-12-01), so a direct message can be answered: `OocChannel.Help`. Players write AHELP to every online admin (Tab, `/ahelp`, the lobby's *Admin help* channel, or "Click to reply" on a PM); admins answer, or write first, with `/pm <ckey>` (or clicking the AHELP line, or the `pm` console command), and the player gets a pinned PM with SS14's `adminhelp.ogg` bwoink (CC0). Admins hear it on AHELPs too, with no cooldown (owner, 2026-12-01). Ticket claiming and kept threads (`admin-tools.md` §3) are not built.
- **A dismissed PM stays in the expanded history** as an ordinary line, and the tab can be dragged anywhere and double-clicked home (owner, 2026-12-01).
- **The look was built straight in USS**, not ported from the UI bible's card. The card (`#gameplay/ooc-column`) now draws everything above in the bible's tokens, fonts and icons, and the column's USS was ported from it (2026-12-01); the bible's motion waits for UiMotion.
- **Replays are marked by the server** (`OocChatMessage.Replay`), not told by timestamp: comparing the server's stamp with the client's clock hid every live line from a player whose clock ran 30 s or more ahead (review, 2026-12-01).
- **The lobby/Escape Chat tab routes slash words** as compose does (`ComposeTargets.RouteChatTab`): an admin's `/pm` typed there used to go out to everyone as OOC (review, 2026-12-01).
- **Talk OOC is bound to F5** (owner, 2026-12-04) rather than left unbound: it opens compose already on OOC. Show OOC Chat stays unbound until the input scheme picks a key.
- **Visual capture** is a PlayMode scenario, `OocColumnScenarios`, which saves `artifacts/ui/ooc-column.png`, rather than a `validate.sh --steps visual` pilot: that step never spawns a body.

## Tests

EditMode: line formatting per channel (tag, name form); fade/recall state; mute refusal in `OocChatRules`. Visual: one `validate.sh --steps visual` capture of the column with all four channels and a persistent line.
