# PDA — design document

> Status: deferred

One canonical spec for the PDA, which other docs lean on: the ID slot that holds it (`id-access.md` §3), the comms history it mirrors (`comms.md` §9), and the construction guide (`crafting.md` §2, §6). It also settles whether PDA-to-PDA private messaging exists, and what its other tabs look like.

**A believable first pass is three tabs:** ID summary, objectives mirror and feed history. The rest of this doc is the full device those grow into.

## 1. Design philosophy

Main HUD §1 sets the governing rule for this whole project: if the 3D model or the world can carry a piece of information, it should, instead of a panel. The PDA exists because some information genuinely can't clear that bar — a scrollable message log, a filterable transcript, a recipe reference list — there's no wound, posture, or lighting state that represents "here's what channel 'med' said ten minutes ago." Rather than let each system that hits this problem invent its own popup, they all dock into one object.

Two rules fall out of that:

1. **The PDA is the fallback, not the default.** Before something becomes a PDA tab, it should already have failed the "can the world carry this" test the way comms' log and crafting's recipe list did. A system that could plausibly show its state on the character model or in the world belongs there instead (this is why your body's condition is on the vitals column and in self-examine, not a PDA tab).
2. **One shared device, many tabs.** Same "one shared mechanism, not parallel systems" principle the hacking interface applied to ID/access and Area applied to power — every future system that needs a reference panel adds a tab to the PDA rather than building its own screen. This doc's job is to make that a real, bounded architecture instead of an ad hoc habit.

Visually and behaviorally it's a **diegetic device screen**, the same pattern already established for the field diagnostic unit, the fabricator, and the AI upload console (`hacking-interface.md` §2) — a real held object whose small screen becomes the interface when opened, not a full-screen takeover and not permanent chrome.

## 2. The device

A physical item, worn in the ID slot with your card inside it (`id-access.md` §3); it has no slot of its own. Opening it from there brings up its screen as a diegetic overlay — same visual treatment as the FDU, rendered in-world-adjacent rather than a browser-style panel takeover.

**It's a real object, not omnipresent access.** No PDA worn or in hand means no PDA tab available at all — the same "physical possession is the gate" rule tools already follow (`surgery.md` §7: a screwdriver isn't ID-gated, having it in hand is the gate). It can be dropped, stolen, or handed off. That's a deliberate consequence, not an edge case to patch around — it makes stealing someone's PDA (and whatever ID is slotted into it) a real, physical act with real stakes, the same way it already is in SS13.

**The card inside.** The PDA has a physical ID-card slot, mirroring SS13. Whatever ID is currently inserted determines the PDA's displayed owner name and job, and is what the ID/access-linked tabs below actually read. This reuses the existing ID/access system wholesale (the same one the hacking interface's permissions panel already reads, `hacking-interface.md` §3) rather than giving the PDA its own identity concept. Swap the ID, the PDA's identity tab updates — no separate binding to maintain.

## 3. Tab architecture

The screen is a simple tab bar. Confirmed and proposed tabs:

**Already committed elsewhere, canonized here:**
- **Comms log** — a mirror of the comms feed's scrollback, which is where the history lives (`comms.md` §9).
- **Construction guide** — reference list of known freeform recipes and their steps (`crafting.md` §2). Same treatment.

**New, defined in this doc:**
- **ID/access summary** — a read-only view of the inserted ID's name, job, and access levels. Directly reuses the ID/access system, the same "crew see only whether their own ID would work" framing the hacking interface's permissions panel already established (`hacking-interface.md` §3) — this tab is that same read, just surfaced on your own device instead of someone else's.
- **Crew manifest** — a list of connected crew: name, job, and a coarse online/offline, alive/no-signal, or in-cryostorage status (`cryogenics.md` §3), pulled from the same ID/access and connection data. Deliberately **does not** include live location — see §5.
- **Messages** — private, address-to-a-person text, distinct from comms' proximity/channel model. See §4 for why this exists and how it's built.
- **Objectives** — a hidden tab, present only for characters holding at least one objective; a read-only mirror of the spawn briefing and the Notes panel, which are where objectives live (`objectives.md` §8). Non-antagonists never see this tab exist.
- **Uplink** — a later pass; until the PDA exists, traitors carry a disguised handheld uplink instead (`antagonist-content.md` §4). A hidden tab, present only for characters holding Traitor antagonist status; telecrystal balance, catalog, and transaction ledger (`antagonist-content.md` §4). Same hidden-tab gating as Objectives, including the same stolen-PDA consequence.

**Mirrored, not owned here:**
- **Ahelp** — admin help is a two-way channel in chat (`admin-tools.md` §3). A PDA tab only mirrors it.

## 4. Private messaging — resolving the gap

Comms (`comms.md`) deliberately scopes to proximity-based local speech and channel-based radio. Neither covers SS13's classic PDA feature: a direct, location-independent text message from one specific person to another. There were two ways to go.

- **Option A — don't add it.** Radio channels already cover cross-station coordination; adding a second, parallel messaging concept risks exactly the "parallel systems" problem this project keeps avoiding.
- **Option B — add it, but as an address mode of the existing system, not a new one.** A private message reuses comms' compose input and message/log backend (`comms.md` §11) — the same event pipeline that already handles local speech and radio — just addressed to a recipient ID instead of a channel or a proximity radius. It logs to both parties' comms/message history the same way everything else does.

**This doc takes Option B.** The use case is real and distinct from radio — quiet one-to-one coordination without broadcasting to an entire department channel, which matters for ordinary crew coordination and matters even more for an antagonist who specifically doesn't want a channel full of witnesses. And because it's an address mode on the existing message backend rather than a new channel type, the cost is genuinely small: no new logging system, no new occlusion/range model (it's not proximity-gated at all, which is the point), just a new "to:" field alongside the existing channel field.

## 5. Crew manifest — the location question, deferred on purpose

SS13's PDA-linked manifest sometimes doubles as a tracking tool (implant-based live location). That's a much bigger decision than a UI tab — it has real antagonist-balance and privacy-within-the-fiction implications, and it overlaps with the AI's camera network (`ai-cyborgs.md`) as the more natural home for "who can see where crew are" as a mechanic.

This doc commits only to the safe, clearly-scoped version: name, job, coarse connection status. Live coordinates are explicitly **out of scope for this pass** (§10) — a plausible future extension, but one that should be designed alongside whatever tracking-implant or AI-sensor system it would actually be gated by, not bolted onto a manifest tab as a side effect of writing this doc.

## 6. Notifications

An incoming message or an ahelp response produces a small, momentary HUD chip — same pattern the alert stack already uses (`main-hud.md` §9): appears, stays legible briefly, clears. No permanent "unread" icon sitting on the ID slot; that would be exactly the kind of standing chrome main HUD §1 rule 3 argues against. Opening the PDA and viewing the relevant tab is what clears it.

## 7. HUD touchpoints

No new permanent chrome — same discipline as every other doc in this project.

- The ID slot is its only always-present footprint, and that slot is there with or without a PDA in it.
- The device screen itself only exists while open, rendered diegetically per §2.
- Notification chips are momentary, per §6.

## 8. Integration notes

| PDA element | Touches existing / needed system |
|---|---|
| Where it's worn | The combined ID slot (`id-access.md` §3; `main-hud.md` §8) |
| Device screen rendering | Diegetic device-screen pattern (`hacking-interface.md` §2) |
| Physical possession as the gate | Existing tool-possession convention (`surgery.md` §7) |
| ID slot, identity binding | Existing ID/access system (`hacking-interface.md` §3) |
| Comms log tab | Mirrors the feed's scrollback (`comms.md` §9) |
| Construction guide tab | `crafting.md` §2, §6 |
| ID/access summary tab | Existing ID/access system, read-only view |
| Crew manifest tab | ID/access + connection data (cross-cutting infra, not designed here) |
| Messages tab | Comms message/log backend (`comms.md` §11) — new address mode (§4) |
| Objectives tab | Mirrors the briefing and Notes panel (`objectives.md` §8) |
| Uplink tab | Telecrystal shop, hidden-tab gating (`antagonist-content.md` §4) |
| Ahelp tab | Mirrors the admin-help channel (`admin-tools.md` §3) |
| Notification chip | Alert-stack momentary-chip pattern (`main-hud.md` §9) |

## 9. Worked examples

**A — Quiet coordination without a department channel:**

| Step | What happens | PDA state |
|---|---|---|
| 1 | A player wants to loop in one specific engineer without broadcasting to the whole engineering channel | Opens PDA, Messages tab, selects the engineer by name from a recent-contacts list |
| 2 | Sends a short message | Delivered instantly regardless of either player's location; logs to both PDAs' history |
| 3 | Engineer isn't currently looking at their PDA | Gets a momentary notification chip; opens PDA at their own convenience to read it |

**B — Stolen PDA as a real physical consequence:**

| Step | What happens | PDA state |
|---|---|---|
| 1 | An antagonist knocks out a security officer and takes their PDA and ID | PDA changes hands as a real item — no separate "hijack" mechanic needed |
| 2 | Antagonist opens it | ID/access summary tab shows the officer's real access levels; antag now has a working credential, not just a prop |
| 3 | Officer's contacts message "them" | Messages arrive at the antagonist's screen, indistinguishable from the real officer unless the recipient gets suspicious some other way |

## 10. Out of scope for this pass

- Live location/tracking tied to the manifest (§5) — deferred pending a tracking-implant or AI-sensor system that would actually gate it
- Admin help itself (`admin-tools.md` §3); the PDA only mirrors it
- Cargo/requisition ordering via PDA — a plausible future hook once an economy/ordering system exists, not designed here
- Notes, ringtones, or other cosmetic PDA features — no gameplay weight, not designed here
- PDA skinning/department color variants — a content/art question, not a systems one

