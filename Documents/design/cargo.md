# Cargo — design document

> Status: active

Resolves a gap three other docs deliberately left as a black box: `shuttles.md` §12 flags "cargo economy specifics" as assumed-to-exist infrastructure, `crafting.md` treats the material silo the same way, and `pda.md` §10 flags "cargo/requisition ordering... a plausible future hook once an economy/ordering system exists." This doc is that system. Builds on the shuttle framework (`shuttles.md`) for delivery, the diegetic device-screen pattern (`hacking-interface.md` §2) for the console, and the ID/access system for approval gating. Money itself (accounts, department budgets and salaries) is `economy.md`.

## 1. Design philosophy

The same test as everywhere else: is a piece of this genuinely good design, or a BYOND-era abstraction that survived out of habit? Two parts of SS13 cargo pass cleanly and one doesn't.

- **Ordering something and physically shipping it in is good design.** A crate has to travel, land, and get opened — that's real, legible, interruptible. Nothing here needs reinventing, just reusing the shuttle framework this project already has.
- **A crate as a real, physical object is good design**, for the same reason wounds and armor wear are: the world carries the information (what's inside, whether it's locked) instead of a UI popup.
- **A silently-ticking background credit number is the one part that doesn't pass.** SS13's cargo budget usually just goes up over time whether anyone did anything or not. That's a hidden mechanism standing in for something that should be traceable — the same category of thing this project has rejected everywhere else (combat's percentage rolls, health's abstract damage bar). If credits move, there should be a real, timestamped reason on a ledger a player can actually read.

Two rules fall out of this:

1. **Every credit gained or spent is a real, logged transaction** — an order placed, an export sold, a departmental grant — never a number that just quietly changes. Same discipline round config's admin history log applies to its own draws (`round-config.md` §5) and the AI's audit trail applies to law changes (`ai-cyborgs.md` §4).
2. **Goods are physical, not inventory entries.** An order doesn't appear in anyone's hands — it appears as a crate, on a shuttle, that has to actually arrive.

## 2. The ordering console

A station-placed device in cargo bay with a machine screen (`main-hud.md` §4).

**First pass: two pads instead of a shuttle.** In this pass there's no cargo shuttle. An approved order arrives, after a delay, as a crate on a **cargo pad** in the cargo bay. Goods go out the same way: staged on an **export pad** beside it and sent from the console (§7). The shuttle round trip (§6) is a later pass. When the shuttle arrives it carries both directions, and the player's part doesn't change: order at the console, collect crates from the bay, stage exports and send them.

**Catalog, not stock.** Unlike a vending machine's finite stock count, the console lists supply packs as standing orders from an off-station supplier — always available, gated by credits rather than availability. Each entry shows a name, its manifest (what's actually in the crate), and a cost.

**The cost is deducted when the order is approved** (§3) from the Cargo budget (`economy.md` §3), visible on screen before confirming. An order placed at the console by Cargo is approved as it's placed; a crew request waits for Cargo. A denied order costs nothing. The approved order then arrives on the cargo pad (first pass) or rides the next shuttle run (§5, later).

## 3. Approval gating

**Cargo spends its budget; the crew asks.** Ordering on the Cargo budget happens at the cargo ordering console, which takes Cargo access. Anyone else files a **request** at the console or from a PDA: what they want and, if they like, why. The reason shows beside the request at the console and is printed on the packing slip. A request costs nothing until someone at the ordering console approves it, which pays for it and sends it on its way, or denies it. A request can ask for the requester's own department to pay, and anyone can buy from their own account without asking (`economy.md` §6). There's no credit threshold and no Command sign-off. The budget is Cargo's to manage, and an unhappy department takes it up with Cargo (or, once there is one, the Quartermaster) over the radio. This is SS13's arrangement: it makes Cargo the department everyone has to talk to.

**Cargo can order for somebody else.** At the console the orderer can type who a pack is for. The crate's label and packing slip then name that person as well, a secure crate opens for their ID instead of the orderer's, and the signature bonus (§4) wants theirs. Something that isn't a crew member's name, such as "the bar", is only written on the crate. /tg/ has no such field: there the crate names the technician.

**Approval requires the console.** Consistent with this project's pattern of keeping authority actions physically located (the AI's upload console, round config's admin screen), granting or denying approval happens at the ordering console itself, not remotely.

**Telling Cargo.** In the first pass the console announces a new request on the cargo radio channel (`comms.md` §6). A PDA with the supply requests app can ask for a pack (`pda.md` §3), but the approve/deny action only exists at the console.

**Departments order some packs free.** Security, Engineering, Medical, Science and Service each have a computer with a Department orders app (`pda.md` §3), as in /tg/. It lists the packs that are that department's business, and none of them costs anyone anything:

- **Whoever has the department's access orders,** by the ID card in the computer, or the one they have on them when there is none in it (`pda.md` §2).
- **The price is a wait.** After an order the department waits before its next one, longer for a dearer pack: about 7 minutes for a 300-credit pack and 14 for a 2000-credit one. The department's radio channel hears when it is over.
- **It needs no approval.** The crate is on its way at once. The Supply channel hears of it, and the console lists it as free, with the department's name.
- **A head of staff with the department's access can cancel it** until the crate comes, which also ends the wait. So far that is only the Captain.
- **The crate's electronic delivery lock opens nowhere but in that department** (§5), and opening it there pays Cargo: 468 credits for a 300-credit pack, 720 for a 2000-credit one. This is what Cargo has to do when its own budget is dry.

## 4. The budget ledger

A history tab on the console — same "real, inspectable data" instinct round config's admin log and the AI's audit trail already established. Every transaction is a timestamped line: order placed (and by whom), order approved or denied (and by whom), a crate sold, a grant received, a payroll paid. Nothing is summarized away; if the budget changed, there's a line explaining why.

**Passive income stays, but it's a logged line, not a silent trickle.** Cargo's departmental grant (`economy.md` §3) credits the budget every five minutes — SS13 tradition, and a reasonable one, since it keeps cargo from being strictly mandatory. The difference here is that it posts as a real ledger entry ("Station grant: +500") at the moment it happens, same as everything else on the ledger, rather than a number that's just always slightly higher than it was.

**The larger, player-driven source is selling exports** (§7) — which is what actually makes cargo a department people staff, rather than a number that goes up on its own regardless.

**Paperwork posts too.** A packing slip handed back at the console (§5) is graded and posts its own line: a reward for a correct slip stamped APPROVED (10% of the order's cost, at least 25), a refund for a wrong slip caught and stamped DENIED (half the cost), a small bonus on top if the recipient signed for it (5%, at least 15), and a penalty for a bad stamp job (10%, at least 25). The line names no one: a stamp can be stolen, and the paperwork can't tell. **The budget never goes below zero:** orders and approvals refuse what it can't cover, and a penalty takes what's left, never more.

## 5. Crates — physical goods

Every order ships in a supply crate. As in /tg/station, a crate blocks movement and players can drag it across the floor and through any door they fit through themselves, though it fills its tile (owner, 2026-12-30; so do freezers, vending machines and the like). The build menu groups supply crates with furniture because they take up walking space. A placed crate behaves like a delivered one. Walking into one stops you, as with a locker; it does not bump along as it does in /tg/. One crate stands on a tile: a delivery takes a free cargo pad, or a tile beside one when every pad is taken or someone is standing on it. A hand truck is a later pass.

**Orders that are alive.** The MULEbot is ordered like anything else, as in /tg/station (800 credits). It comes in with its crate and stands beside it, since a crate here holds only items. How it carries crates to the departments is in [bots.md](bots.md).

**The crate's label names the pack and who ordered it**, visible via examine without opening it (`examine.md` §5, §7) — "Medical Supplies, ordered by Hector Duarte", "purchased by" for a private purchase, and whom it is for when Cargo ordered it for somebody. The contents aren't on the label: they can change once the crate is open, and they're on the slip.

**The manifest is a packing slip taped to the crate** (the /tg/ manifest loop). Every crate ships with a printed sheet of paper (`paper.md` §6): order, pack, cost, orderer, approver, a checklist of the contents, and a box to stamp. Anyone can tear it off with an empty hand, even while the crate is closed or locked, and stick it back on. The receiving tech checks the contents against it, stamps it APPROVED if they match or DENIED if they don't, and hands it back at the console (§4).

**One slip in twenty is wrong**, as on /tg/: an item it lists was never packed (and really is missing from the crate), or it names a different pack or orderer than the crate's label. Catching a wrong slip earns a refund; approving one, or denying a correct one, costs (§4). Anyone can hand a slip in.

**How a crate opens depends on the crate**, as on /tg/. An ordinary lid comes off by hand and can be put back. A wooden crate is nailed shut and takes a crowbar, matching the tool-possession-as-gate convention already used everywhere (`surgery.md` §7). A secure crate (weapons, restricted chemistry) is ID-locked (`id-access.md` §3, §6): it opens for the ID of whoever ordered it or whom it is for, or for one with the access its pack asks for. Cargo's own orders of a pack that asks for access open to that access alone. As in /tg/, a crate Cargo didn't pay for is always locked, whatever is in it: one bought privately opens for its buyer's ID only, and one charged to a department for that department's people. Wooden crates can't be locked. Its lights show red while locked and green once unlocked.

**A crate a department ordered free (§3) has a delivery lock on top of that.** Outside the department's rooms it buzzes "Access denied until delivery!", whoever tries and with whatever tool, and the export pads won't send it. In any of those rooms anyone opens it as they would any other crate, and the lock burns out in a shower of sparks. A cryptographic sequencer burns it out anywhere, and then Cargo isn't paid. On a station without a room for that department the crate comes without the lock. Its slip is never wrong.

## 6. The cargo shuttle

Reuses the shuttle framework wholesale (`shuttles.md`) — this doc doesn't touch movement, docking, or collision. It's a new roster entry alongside the sketches already in that doc's §10, which now points back here (a companion edit there, the same way rendering/lighting flagged its own companion edit to Area).

**Default behavior:** docked at cargo bay. A **call button at the console** sends it on a round trip to the off-station trade dock and back — a short, real transit time, not an instant swap. This is deliberately smaller than the emergency shuttle's call/timer/point-of-no-return shape (`shuttles.md` §9) — a supply run, not an evacuation decision — so it's just autopilot-out, dock, autopilot-back.

**On departure:** any queued, approved orders load as crates automatically. Whatever is staged on the export pad (§7) loads as outbound cargo; the shuttle replaces the first pass's send button.

**On return:** ordered crates unload into cargo bay. Exports get appraised at the trade dock before the return leg; their value posts to the ledger the moment the shuttle docks back.

**It can still be hijacked.** Same helm and manual-control framework as any other shuttle (`shuttles.md` §6) — an antagonist commandeering the cargo shuttle is a real possibility this doc doesn't need to prevent, just inherit the existing consequences for.

## 7. Exporting & selling

An **export pad** in the cargo bay is where outbound goods get staged. Crew carries or drags anything on the price table onto the pads, loose or packed in a crate or a parcel. A bay has several side by side, and they are sent together.

**First pass: the pad sends.** The console's Exports tab lists what stands on the pads and what it would bring. **Send exports**, for a Cargo ID, sends it all off-station at once. It's appraised on the spot and paid into the budget: one ledger line per kind of good, "Sold: steel sheets (20) for 98." Anything the price table doesn't list stays on the pad, out of whatever held it, so nobody loses a keepsake to a misclick. A stamped packing slip on the pad is settled as if handed in (§4). Nothing is sent while a person, a creature (alive or dead), a brain or the nuclear disk is on a pad or packed in something there. Once the cargo shuttle exists, the pad's contents ride its outbound leg instead and are paid when it docks back (§6).

**The price table is /tg/'s** (`code/modules/cargo/exports/`): every good of theirs the game has, at their price.

| Good | Credits |
|---|---|
| Supply crate; a wooden one | 200; 40. Sending crates back is the job's steady income |
| Steel, glass | 5 a sheet, by the whole sheets of it in rods, tiles and shards |
| Plasma | 80 a sheet |
| Reinforced steel; reinforced glass; wood; cable | 82; 4; 10 a plank; 0.2 a piece |
| Emitter, disposal pipe dispenser, tesla coil, grounding rod | 550, 500, 450, 240 |
| Water tank; fuel tank | 100, and up to 80 or 160 more for how full it is |
| Gas canister | 10, if it still holds gas |
| Security helmet or vest, stun baton; taser, laser gun | 100; 200 |
| Space suit and helmet; radiation suit and hood; biosuit and hood | 60 and 30; 40 and 20; 40 and 20. A Syndicate suit and helmet: 120 and 60 |
| Hand tools, headsets, scanners, masks, extinguishers | 2 to 15. A data disk 40, a rapid pipe dispenser 100 |
| Food | 10 a serving, but nothing Botany grows |
| Organs | 20; a heart 40 |

Circuit boards, power cells, machine parts and lockers sell for nothing, as in /tg/. Steel, glass and plasma follow a stock market there; here they keep its starting price.

**A good sells for less the more of it goes out,** a twentieth off for each, and its price comes back over ten minutes. Sheets fall slower. Crates, machines, tanks, organs and plasma never fall. Selling is a steady earner for a department that keeps clearing up, not a way to strip the station for one big payout.

**No pack sells back for more than it cost,** its crate and packing slip included. A pack's price follows from that.

**The universal scanner** (/tg/'s) is Cargo's hand tool; a Cargo Technician starts with one in hand. It is held out and aimed as the light replacer is (`cleaning.md` §3): what it points at shows green where a click would work and red where not, and a click does it, within arm's reach. Not aimed, clicks do what they always do, and it is in the right-click menu. It does two jobs, switched by using it or with the throw key while it is aimed:

- **Export scanner:** points at a thing, wrapped or not, and says what it and everything in it would sell for.
- **Sales tagger:** registers an ID card, then sticks a barcode on a wrapped parcel or crate. When Cargo sells it, half the price goes to that card's account and the rest to the budget; the half can be set lower. So the crew have a reason to bring Cargo what they find. Each barcode takes a slip of paper: it holds twenty, starts with ten, and a sheet loads ten more. Unwrapping the parcel loses its barcode.

/tg/'s third job, pricing goods for a custom vending machine, waits for those machines.

## 7a. Civilian bounties

/tg/'s, whole: something for anybody to do for money, which Cargo gets paid for too.

**A bounty terminal** is a computer a mapper sets up as one, with a **bounty pad** within four tiles. It works for the ID card in it, or the one its user has on them (`pda.md` §2; /tg/'s console wants the card in it).

| Bounties | Who | What |
|---|---|---|
| Personal | One card at a time | Three to pick from: one anybody can do, the others for that card's job (any kind for a job with no list of its own). Another three after five minutes, or at once when one is done. Better parts in the pad shorten the wait |
| Station | Everybody | A list of five, longer with a big crew, which anybody adds to. One in five is high priority and pays half as much again. Each one done is replaced, and every three done make the list one longer. It prints on paper |

**Sending:** what is wanted goes on the pad and the terminal sends it after three seconds. What nobody asked for stays there. Security's usual bounty is a **patrol** instead: so many metres on foot in one part of the station with the ID card along, which tells its holder how far they are.

**A finished bounty is a cube,** not money. Sold on an export pad (§7) it pays:

| Share of the price | To |
|---|---|
| Three tenths | Whoever did it, split by how much each brought |
| A tenth | Whoever scanned it on the export pad with the universal scanner (somebody who also did it gets the larger share only) |
| The rest | Cargo's budget |

It pays a fifth more for the first five minutes. After that Supply's radio asks for it, less and less often. So a bounty needs Cargo, and Cargo hears of it.

**Only what the crew can finish today is asked for** (owner, 2026-12-31):

- **Goods they can make, buy or find:** spears, a stocked toolbox, donk-pockets, drinks, convermol, and patrols.
- **Goods they can only find,** only while the station has enough of them: paper bins, water and fuel tanks, a PACMAN, an emitter, a tesla coil. So a small station is asked for less.
- **Not yet,** each for want of the work behind it: organs (surgery), crops (botany), popcorn and bread (cooking), contraband (nobody but an antagonist gets any), dead mice (rats don't come aboard by themselves), a flamethrower (no recipe), running tablets (nowhere to get spares).
- **Never:** things SS3D lacks, and furniture that can't be dragged onto a pad (potted plants, power storage units, computers).

## 8. Mining — the natural hook, not designed here

Mining (ore veins, extraction tools, an actual trip to an asteroid or exploration site) is its own system and a large enough one to deserve its own pass — flagged the same way this project has flagged the material silo and R&D tree elsewhere: assumed to exist as an input, not redesigned here.

The interface point is exactly §7's export loop: raw or processed ore is just another good that gets crated and either exported for credits through this system, or fed directly into the existing material silo (`crafting.md` §5) if the mining doc decides unprocessed material should bypass cargo entirely. Both destinations already exist; mining's own design should pick between them, not this one.

## 9. HUD touchpoints

No new permanent chrome.

- The console is the only screen — diegetic, on-demand, per §2.
- Crate contents render via examine, not a panel (§5).
- No persistent HUD readout, consistent with main HUD's minimal-chrome rule: the budget total shows at the console, and on the ID card of someone Cargo pays (`economy.md` §2).
- A new request is a line on the cargo radio channel, not a standing icon (§3).

## 10. Integration notes

| Cargo element | Touches existing / needed system |
|---|---|
| Ordering console screen | Machine screen (`main-hud.md` §4) |
| First-pass delivery and exports | Cargo pad and export pad in the cargo bay (§2, §7) |
| Order approval gate | ID/access check (`id-access.md` §6) |
| Department orders | A station computer and its app (`pda.md` §3), the ID card it goes by (`pda.md` §2), the department's rooms and radio channel (§3, §5) |
| Approval-pending notification | Cargo radio channel (`comms.md` §6) |
| Budget ledger | Same real-inspectable-transaction discipline as round config's admin log (`round-config.md` §5) and the AI's audit trail (`ai-cyborgs.md` §4) |
| Crate as physical object | Existing heavy-object move convention; tool-possession-as-gate for prying a wooden crate (`surgery.md` §7) |
| Crate label | Examine system (`examine.md` §5, §7): pack and orderer |
| Packing slip | A sheet of paper: printed, stamped, signed, handed back at the console (§4, §5) |
| Secure crate | The orderer's ID, or an access check (`id-access.md` §6) |
| Cargo shuttle | Shuttle framework (`shuttles.md` §10) — new roster entry, that doc now points back here |
| Manual shuttle hijack | Existing helm/collision model (`shuttles.md` §6, §9) |
| Export appraisal / pricing | §7's price table, read by the console and the universal scanner; exact values a balancing pass |
| A barcode's cut | The seller's bank account (`economy.md` §3); wrapped parcels (`disposal.md` §4) |
| The budget itself, payroll, department and private orders | `economy.md` §3, §4, §6 |
| Mining ore as sellable/sourced good | Future mining doc; material silo (`crafting.md` §5) as the alternate destination |

## 11. Worked examples

**A — Routine order:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | Cargo tech browses the catalog, picks a medical resupply pack | Console shows manifest and cost before confirming |
| 2 | Order confirmed at the console | Budget deducts immediately; ledger logs the order; the crate is on its way |
| 3 | The crate arrives on the cargo pad | Its packing slip is taped on; the label reads via examine |
| 4 | Later, once the cargo shuttle exists | The tech calls the shuttle, and the crate unloads from it into the cargo bay instead |

**B — A crew request:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer files a request for a bulk armor-plate shipment at a request console, with a reason | Budget isn't touched yet; the request sits pending and the cargo channel hears about it |
| 2 | The cargo tech weighs it against what's left in the budget, and asks the engineer over the radio whether half will do | Nothing changes until someone at the ordering console decides |
| 3 | The tech approves it at the console | Budget deducts now; ledger logs both the request and the approval, with both names attached |
| 4 | The crate arrives as in example A | The tech takes it to Engineering, or the engineer collects it |

**C — Selling salvage:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer clears spare plating from a maintenance job, wraps it, and has Cargo stick the engineer's barcode on it | The tech puts it on an export pad beside three empty crates |
| 2 | The tech reads the total on the console's Exports tab and presses Send exports | The pads empty; everything on them is appraised at once |
| 3 | Ledger updates | "Sold: crates (3) for 600" and "Sold: steel sheets (20) for 98, 49 of it to the crew on its barcode": real lines, not a background tick. The engineer's account gets the 49 |
| 4 | Later, once the cargo shuttle exists | The same staged crate rides the shuttle's outbound leg instead, and its line posts when the shuttle docks back |

**D — A department's free order:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer wearing their ID sits down at Engineering's computer and orders an Engineering toolkit | Free. Supply hears of it, and Engineering waits 8 minutes for its next order |
| 2 | The crate comes to the cargo pad, locked until delivery | The tech drags it to Engineering |
| 3 | It is opened in there | The lock sparks and burns out, and the ledger gains 504 credits: "Order #7: Engineering toolkit, brought to Engineering" |

## 12. Out of scope for this pass

- The mining/ore-extraction system itself (§8) — a separate, larger pass
- Exact catalog contents and prices (a balancing pass, not a design decision)
- Tuning export prices away from /tg/'s, and its stock market and custom vending machines (§7)
- Black-market or antag-specific ordering variants (a gamemode-specific extension, not a base mechanic)
- Persistence of the budget across rounds — server meta layer (`persistence-save.md` §4)
- Full server-side transaction logging beyond the console's own ledger tab (server logging, cross-cutting infra)

