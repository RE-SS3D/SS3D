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

A station computer (`pda.md` §2) in the cargo bay that opens on the **Supply** app. Whoever is at it can do everything on it, with no ID card at all, as in /tg/ (owner, 2027-01-01): the bay's door is what keeps others out. Only buying privately takes a card.

- **The shop:** one category of packs at a time, a search that also looks inside the crates, and what is in a pack when its line is opened.
- **Buy privately:** one switch under the categories, off until it is turned on, as in /tg/. On, every order is paid from the account behind the ID card: the prices turn yellow and show what the buyer pays, and every button says **Buy**. Off, nothing can be bought by mistake: goodies show "Private only" in place of a price, and can't be ordered. It turns itself off when the app is closed or the card changes, so the next person at the console doesn't pay without knowing (/tg/'s stays on). The PDA has the same switch.
- **The shuttle:** where it is between CentCom and the cargo bay, and how long until it arrives.
- **The next shipment** beside the shop with what it costs and what the budget has left, the crew's requests, the ledger (§4), and the button that sends the shuttle.
- **On any other computer or a PDA** the crew see their own orders and how far each has come, instead of the shipment. A head of staff or a cargo technician sees the shipment and the requests there too (§3).

**The cargo shuttle carries everything, both ways** (§6). **Call shuttle** on the console brings it from CentCom with what is in the cart; **Send to CentCom** takes away whatever is aboard to be sold (§7). The player's part: fill the cart, call the shuttle, unload it at the bay, load what is to be sold, send it back.

**Catalog, not stock.** Unlike a vending machine's finite stock count, the console lists supply packs as standing orders from an off-station supplier — always available, gated by credits rather than availability. Each entry shows a name, its manifest (what's actually in the crate), and a cost.

**Orders wait in a cart, and are paid when they ship,** as in /tg/. What is ordered at the console, or by a head of staff or a cargo technician, goes in the cart at once; a crew request goes there when it is approved (§3). In the cart an order costs nothing, and Cargo can change how many there are or take it out. Only a department's free order is its own to cancel. The cart is paid for as the shuttle leaves CentCom, so an order added in the few seconds it takes to start its engines still comes along. Each order is charged to whoever pays for it (`economy.md` §6). One they can't pay for, or that there is no room for aboard, stays in the cart and the rest ships. A denied order costs nothing.

**Several at once.** An order is for 1 to 50 of a pack, and the cart and the requests hold no more than 50 of it together. Each is its own crate with its own number and slip; the console shows those alike on one line. The console lists the cart and the requests only, as /tg/'s does: what was taken out, denied or shipped is in the ledger.

**The requisition form.** Calling the shuttle prints a sheet with everything that was in the cart: each pack, its order number, who ordered and paid, the access it is locked to, and the reason given.

**Goodies** are /tg/'s small things, such as a mug, a pair of insulated gloves or a first aid kit, which only an account can buy (`economy.md` §6). They come in a case instead of a crate (§5). Weapons among them need Security's access to buy.

**Coupons.** A cigarette pack has one on its back, to tear off with the pack in hand once it is empty (`smoking.md` §5). It takes 10, 15, 20, 25 or 50% off one order of one pack, nearly always a goody. Used on the console it is put in there, and the next order of that pack from that console gets it. Taking that order out of the cart gives the coupon back.

## 3. Approval gating

**The console orders; the crew asks.** What is ordered at the cargo ordering console is on the Cargo budget. On any other computer or a PDA the crew file a **request**: what they want and, if they like, why. It needs no card, but without one only Cargo can pay. The reason shows beside the request and on the requisition form. Someone at the ordering console approves it, which puts it in the cart (§2), or denies it. A request can ask for the requester's own department to pay, and anyone can buy from their own account without asking (`economy.md` §6). There's no credit threshold. The budget is Cargo's to manage, and an unhappy department takes it up with Cargo (or, once there is one, the Quartermaster) over the radio. This is SS13's arrangement: it makes Cargo the department everyone has to talk to.

**A head of staff or a cargo technician orders from anywhere,** as in /tg/. By their card, which has Command access and a department that pays them, or Cargo's access and Cargo's pay (then the budget is Cargo's), the Supply app on a PDA or any computer:

- **orders straight into the cart,** from their own department's budget or Cargo's;
- **approves and denies requests.** Their own department pays for what they approve, whoever was asked to;
- **takes things out of the cart.** They can't raise an amount there, and a coupon used on what is taken out is lost.

The shuttle stays the console's.

**Who is offered what.** The console sells every pack. Elsewhere the packs of Medical, Engineering and the Janitor are only there for a card with that department's access, as in /tg/.

**Telling Cargo.** When the crew ask for or buy something away from the console, the Supply channel (`comms.md` §6) hears "A new order has been requested.", at most twice a minute. Who, what and why is on the console.

**Departments order some packs free.** Security, Engineering, Medical, Science and Service each have a computer with a Department orders app (`pda.md` §3), as in /tg/. It lists the packs that are that department's business, and none of them costs anyone anything:

- **Whoever has the department's access orders,** by the ID card in the computer, or the one they have on them when there is none in it (`pda.md` §2).
- **The price is a wait.** After an order the department waits before its next one, longer for a dearer pack: about 7 minutes for a 300-credit pack and 14 for a 2000-credit one. The department's radio channel hears when it is over. An administrator's `orderwait` ends it for every department, `orderwait medical` for one.
- **It needs no approval.** It goes straight in the cart. The Supply channel hears of it, and the console lists it as free, with the department's name.
- **The screen says who pays and how far each order is:** the department's free orders and those out of its budget, each waiting for approval, approved, denied, on the shuttle or arrived.
- **A head of staff with the department's access can cancel it** until it ships, which also ends the wait. So far that is only the Captain.
- **The crate's electronic delivery lock opens nowhere but in that department** (§5), and opening it there pays Cargo: 468 credits for a 300-credit pack, 720 for a 2000-credit one. This is what Cargo has to do when its own budget is dry.

## 4. The budget ledger

A history tab on the console — same "real, inspectable data" instinct round config's admin log and the AI's audit trail already established. Every transaction is a timestamped line: order placed (and by whom), approved, denied or taken out of the cart (and by whom), shipped and paid for, a crate sold, a grant received, a payroll paid. Nothing is summarized away; if the budget changed, there's a line explaining why.

**Passive income stays, but it's a logged line, not a silent trickle.** Cargo's departmental grant (`economy.md` §3) credits the budget every five minutes — SS13 tradition, and a reasonable one, since it keeps cargo from being strictly mandatory. The difference here is that it posts as a real ledger entry ("Station grant: +500") at the moment it happens, same as everything else on the ledger, rather than a number that's just always slightly higher than it was.

**The larger, player-driven source is selling exports** (§7) — which is what actually makes cargo a department people staff, rather than a number that goes up on its own regardless.

**Paperwork posts too.** A packing slip that comes back to CentCom on the shuttle (§5) is graded and posts its own line, at /tg/'s rates (`code/modules/cargo/exports/manifest.dm`):

| The slip | Stamped | Pays |
|---|---|---|
| Correct | APPROVED | 12% of the order's cost, at most 120 |
| Wrong | DENIED | The order's cost back, and 24% on top, at most 240 |
| Either | The other way round | Costs 48% of the order's cost, at most 480 |
| Either | Not at all | Nothing, and it is gone |

The line names no one: a stamp can be stolen, and the paperwork can't tell. **The budget never goes below zero:** an order it can't cover doesn't ship, and a penalty it can't pay in full takes nothing, as in /tg/.

## 5. Crates — physical goods

Every order but a few goodies (below) ships in a supply crate. As in /tg/station, a crate blocks movement and players can drag it across the floor and through any door they fit through themselves, though it fills its tile (owner, 2026-12-30; so do freezers, vending machines and the like). The build menu groups supply crates with furniture because they take up walking space. A placed crate behaves like a delivered one. Walking into one stops you, as with a locker; it does not bump along as it does in /tg/. One crate stands on a tile. A hand truck is a later pass.

**Machines come packed in their crate,** like everything else: emitters, generators, full tanks and the janitorial cart. They come out when the lid does, each on a free tile around the crate and with its bolts undone, so the crate's lock guards them and one drag brings the whole order where it's going. With no free floor they stay inside, and examining the open crate says so; clear some, then close and reopen it.

**Orders that are alive.** The MULEbot is ordered like anything else, as in /tg/station (800 credits). It comes with its crate and steps out beside it once the shuttle has docked, since creatures don't ride the shuttle. How it carries crates to the departments is in [bots.md](bots.md).

**The crate's label names the pack and who ordered it**, visible via examine without opening it (`examine.md` §5, §7) — "Medical Supplies, ordered by Hector Duarte", "purchased by" for a private purchase. The contents aren't on the label: they can change once the crate is open, and they're on the slip.

**The manifest is a packing slip taped to the crate** (the /tg/ manifest loop). Every crate ships with a printed sheet of paper (`paper.md` §6): order, pack, cost, orderer, approver, the station it is for, a checklist of the contents, and a box to stamp. Anyone can tear it off with an empty hand, even while the crate is closed or locked, and stick it back on. The receiving tech checks the contents against it, stamps it APPROVED if they match or DENIED if they don't, and puts it aboard the shuttle, loose or in a crate (§4).

**Some slips are wrong**, in the ways /tg/'s are. Each happens to one in twenty by itself, so a slip can have two:

| Mistake | Which crates |
|---|---|
| It is for another station. The requisition form (§2) has the right name | Any, from five minutes into the round |
| It leaves out up to half of what is in the crate | Not a locked crate or goodies |
| A tenth of what it lists, and at least one thing, was never packed. Never together with the one above | Neither those nor a wooden crate |

Catching a wrong slip earns a refund; approving one, or denying a correct one, costs (§4).

**How a crate opens depends on the crate**, as on /tg/. An ordinary lid comes off by hand and can be put back. A wooden crate is nailed shut and takes a crowbar, matching the tool-possession-as-gate convention already used everywhere (`surgery.md` §7). A secure crate (weapons, restricted chemistry) is ID-locked (`id-access.md` §3, §6): it opens for an ID with the access its pack asks for and for no other, whoever ordered it. As in /tg/, a crate Cargo didn't pay for is always locked, whatever is in it: one bought privately opens for its buyer's ID only, and one charged to a department for that department's access, along with the pack's. Wooden crates can't be locked. Its lights show red while locked and green once unlocked.

**A crate a department ordered free (§3) has a delivery lock on top of that.** Outside the department's rooms it buzzes "Access denied until delivery!", whoever tries and with whatever tool, and the shuttle won't leave with it. In any of those rooms anyone opens it as they would any other crate, and the lock burns out in a shower of sparks. A cryptographic sequencer burns it out anywhere, and then Cargo isn't paid. On a station without a room for that department the crate comes without the lock. Its slip is never wrong.

**Goodies come together.** Up to five that one person bought come in one **order case**: a briefcase with a keypad, carried in a hand, that opens for its buyer's ID only and says "Incorrect bank account!" to anybody else's. A cryptographic sequencer breaks the lock. Its slip is inside. From the sixth on the buyer pays 700 credits for a crate, once a shipment, and everything comes in that; what doesn't fit one crate comes in another. Nothing is ever missing from goodies.

**A toolbox comes with its tools in it,** as in /tg/, in the Toolbox crate and as a goody.

## 6. The cargo shuttle

It flies, docks and keeps its air as any shuttle does (`shuttles.md`), and plays as /tg/'s (`code/modules/shuttle/mobile_port/variants/supply.dm`, `code/modules/cargo/orderconsole.dm`). Nobody steers it, and it throws nobody off their feet.

**It waits at CentCom** until Cargo calls it. Each way takes a minute, after about 5 seconds to start its engines. The console says where it is and counts the seconds. It can't be called back or hurried on the way.

| | Coming | Going |
|---|---|---|
| The button | **Call shuttle** | **Send to CentCom** |
| As its engines start | What goes in the cart still comes along | The hatch stays open, and more can be put aboard |
| As it leaves | The cart is paid for (§2). Each crate stands on a free tile of the deck picked at random, and one that finds no room stays in the cart, unpaid | The hatch shuts |
| As it arrives | The crates are delivered | Everything aboard that isn't bolted down is sold (§7), or is gone |

**Nobody rides it.** It refuses to leave while a person, a creature (alive or dead), a brain, the nuclear disk, mail (§6a) or a crate with a delivery lock on it (§5) is aboard, wherever it is packed, in a locker bolted to the deck too. Whoever steps on in the few seconds before the hatch shuts rides along. At CentCom they, and anything else it won't take, are put straight back in the bay, unharmed, a bolted locker torn off its bolts, and CentCom complains of it. Creatures don't ride: they are put back as it leaves.

**Where it docks.** A mapper marks the cargo bay's airlock with a **cargo dock** (`creative-mode.md`). On a map without that mark it uses the airlock nearest the ordering console, of those Cargo's ID opens with room for the shuttle outside. If there is none the console says so and nothing is sent or paid.

**Its deck holds thirty crates.** Its hatch takes Cargo access.

**Later:** taking its helm, as with any other shuttle (`shuttles.md` §5, §6).

## 6a. Mail

Every ten minutes of the shift mail comes in at CentCom for the crew: two pieces for each of them alive, six at most. None comes on a Sunday. The next cargo shuttle brings all of it in a **mail crate**, as /tg/'s does (`code/game/objects/items/mail.dm`, `SSeconomy`). The crate is free, stands beside the orders and opens by hand. With no free tile on the deck the mail waits for the next trip; more than the crate holds is lost.

**Each piece has a name on it**: "mail for Ada Vance (Doctor)". Seven in ten are letters with one thing inside, the rest thick envelopes with two. The paper has the colour of the department that pays the addressee. Nobody gets a second piece in one crate: what is left over is junk mail, with no name of a crew member, which anybody may open.

**Only whoever it is for can open it**, in their hand, in a second and a half. It goes by the person, not by their ID: anybody else is told "You can't open somebody else's mail! That's illegal!" Mail for somebody who is gone for good opens for anyone.

**Cargo delivers it** by hand, or sets a destination tagger to the department and drops it down a disposal chute, as a parcel. CentCom won't take mail back: the shuttle doesn't leave while any is aboard. Nobody is paid for delivering it; the round's summary says how many pieces the crew opened.

**What is inside** is /tg/'s list, as far as the game has the things: space cash (`economy.md` §7), a drink, a snack or a donk pocket for anybody, and something for the job, such as cleaner grenades for the janitor or a health scanner for a doctor.

**Testing it:** an administrator's `mail now` in the console brings mail in a second later, also on a Sunday; `mail status` says how much is waiting. Nothing in the game says when mail is coming, as in /tg/.

**Later:** the mail bag and the mail sorting machine, which need models, and the traitor's counterfeit mail.

## 6b. CentCom borrows the shuttle

Now and then CentCom asks to borrow the cargo shuttle, as in /tg/'s shuttle loan (`code/modules/events/shuttle_loan/`). It is announced to the whole station, signed by the division that asks, and the supply console shows it under the shuttle with a **Lend shuttle** button.

- **When:** three times a round at most, first between 7 and 20 minutes in, then 10 to 20 minutes after the last one ended. None comes twice for the same reason in a round. The times are ours: /tg/ leaves them to its random events, which the game doesn't have.
- **Answering it is Cargo's choice.** An offer nobody answers is gone after about 17 minutes. It can be taken only at a supply console, while the shuttle is at CentCom. The console doesn't say what it pays.
- **Once lent,** CentCom pays at once if it pays at all, and the shuttle comes by itself in five minutes with what it was lent for. The cart stays as it is, and mail waits too.

| Who asks | What comes | What Cargo gets |
|---|---|---|
| Supply Department | Seven crates ordered twice: oxygen, security supplies, food ingredients, engineering tools and gear, plasma, medical supplies. No packing slips | The crates |
| Security Division | A Syndicate bomb, bolted down and ticking, and a note. Three to five minutes are left when it docks. Defuse it as any other (`explosives-destruction.md` §6) | 45,000 cr, whatever becomes of it |
| Paperwork Division | Seven documents, each for the stamp of one head: Captain, Quartermaster, and the heads of personnel, security, engineering, medical and research | 600 cr for each sent back with its stamp; 600 cr less for each sent back without. A fine the budget can't pay takes nothing |

**Testing it:** an administrator's `loan now` has CentCom ask a second later, `loan now bomb`, `resupply` or `paperwork` for that reason; `loan status` says what is going on.

**Later:** /tg/'s other reasons need things the game doesn't have: Syndicate hijackers, Russians and bears, giant spiders, bees, pizza, virus samples, and the mail strike, a trait of the station. Also the robotics and weed control crates, the dirt that comes with the resupply, and photocopied paperwork, which CentCom may or may not take.

## 7. Exporting & selling

**Whatever is aboard the cargo shuttle when it reaches CentCom is sold** (§6): loose on the deck, in a crate or in a parcel. Each kind of good is one ledger line, "Sold: steel sheets (20) for 98." Nothing comes back: what the price table doesn't list is gone too, as in /tg/, so look at what you load. Stamped packing slips are graded with the rest (§4).

**CentCom's message** on the console says what it got the last time, and what it paid for each. Before the first trip it asks for the stamped manifests back.

**The price table is /tg/'s** (`code/modules/cargo/exports/`): every good of theirs the game has, at their price.

| Good | Credits |
|---|---|
| Supply crate; a wooden one | 200; 40. Sending crates back is the job's steady income |
| Steel, glass | What the materials market says (§7b), about 5 a sheet, by the whole sheets of it in rods, tiles and shards |
| Silver, gold, titanium, uranium, bluespace crystal, diamond; stock blocks | What the materials market says (§7b) |
| Plasma | 80 a sheet |
| Reinforced steel; reinforced glass; wood; cable | 82; 4; 10 a plank; 0.2 a piece |
| Emitter, disposal pipe dispenser, tesla coil, grounding rod | 550, 500, 450, 240 |
| Water tank; fuel tank | 100, and up to 80 or 160 more for how full it is |
| Gas canister | 10, if it still holds gas. /tg/ pays for rare gases in it too, none of which the game has |
| Security helmet or vest, stun baton, taser; laser gun | 100; 200. Our taser stands in for /tg/'s disabler, in the shop too |
| Space suit and helmet; radiation suit and hood; biosuit and hood | 60 and 30; 40 and 20; 40 and 20. A Syndicate suit and helmet: 120 and 60 |
| Hand tools, headsets, scanners, masks, extinguishers | 2 to 15. A data disk 40, a rapid pipe dispenser 100 |
| Food | 10 a serving, but nothing Botany grows |
| Organs | 20; a heart 40 |

Circuit boards, power cells, machine parts and lockers sell for nothing, as in /tg/.

**A good sells for less the more of it goes out,** a twentieth off for each, and its price comes back over ten minutes. Prices start afresh each round. Sheets fall slower. Crates, machines, tanks, organs and plasma never fall.

**Every five minutes two to four kinds of goods sell for three times their price,** until the next ones are picked, as in /tg/. Nobody is told: the universal scanner shows it. Selling is a steady earner for a department that keeps clearing up, not a way to strip the station for one big payout.

**No pack sells back for more than it cost,** its crate included, unless its goods are among those. This is /tg/'s rule, which doesn't count the packing slip's reward.

**Packs cost what /tg/'s do and hold what theirs do,** less what the game doesn't have. An emitter crate's lock takes both Command and Engineering access, for /tg/'s Chief Engineer's. Sheets are not packs: they are bought at the materials market (§7b).

**What is still not sold,** of /tg/'s packs:

- **Nothing of the sort in the game yet:** bomb, fire and plain space suits, riot and bulletproof gear, blood, chemicals and surgery tools, seeds and garden gear, animals, instruments, toys, mechs, modules and implants.
- **Would fill a room:** the solar panel crate, twenty-one panels that /tg/ packs as parts to put together. It waits for such a part, and so do the conveyor and shuttle engine crates.
- **Waits for a system:** weapons that Science has to research first (the ion rifle), what a hacked console sells, and refills for vending machines.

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

**The screen** shows the bounty as a contract on paper, and beside it what stands on the pad now and whether it counts.

**Sending:** what is wanted goes on the pad and the terminal sends it after three seconds. What nobody asked for stays there. Security's usual bounty is a **patrol** instead: so many metres on foot in one part of the station with the ID card along, which tells its holder how far they are.

**A finished bounty is a cube,** not money. Sent to CentCom on the cargo shuttle (§7) it pays:

| Share of the price | To |
|---|---|
| Three tenths | Whoever did it, split by how much each brought |
| A tenth | Whoever scanned it aboard the shuttle with the universal scanner (somebody who also did it gets the larger share only) |
| The rest | Cargo's budget |

It pays a fifth more for the first five minutes. After that Supply's radio asks for it, less and less often. So a bounty needs Cargo, and Cargo hears of it.

**Only what the crew can finish today is asked for** (owner, 2026-12-31):

- **Goods they can make, buy or find:** spears, a stocked toolbox, donk-pockets, drinks, convermol, and patrols.
- **Goods they can only find,** only while the station has enough of them: paper bins, water and fuel tanks, a PACMAN, an emitter, a tesla coil. So a small station is asked for less.
- **Not yet,** each for want of the work behind it: organs (surgery), crops (botany), popcorn and bread (cooking), contraband (nobody but an antagonist gets any), dead mice (rats don't come aboard by themselves), a flamethrower (no recipe), running tablets (nowhere to get spares).
- **Never:** things SS3D lacks, and furniture that can't be dragged onto the bounty pad (potted plants, power storage units, computers).

## 7b. The materials market

/tg/'s galactic materials market, whole: sheets bought and sold at a price that moves all shift.

**A market terminal** is a computer a mapper sets up as one. Like the bounty terminal it goes by the ID card in it, or the one its user has on them.

| Material | Price to begin with | Range | Sheets, about |
|---|---|---|---|
| Steel; glass | 5 | 0 to 15 | 5,000 |
| Silver | 50 | 25 to 150 | 1,000 |
| Gold | 125 | 62 to 375 | 200 |
| Titanium | 125 | 62 to 375 | 1,000 |
| Uranium | 100 | 50 to 300 | 200 |
| Bluespace crystal | 300 | 150 to 900 | 50 |
| Diamond | 500 | 250 to 1,500 | 50 |

**Prices move every minute,** the way each material's trend goes, which the screen shows: up, down or steady for a few minutes at a time. The further a price is from where it began, the likelier it turns back. Now and then something happens to one (a boost, a drop, a reset, a rush to the highest price, or an embargo that empties its stock for a minute), and the screen's news says what.

**Buying:** 1, 5, 10, 25 or 50 sheets at a time, at the price of that moment, on one open order that comes in a crate with the next cargo shuttle. The crate adds 200 once. A click adds to the order without asking, as in /tg/: nothing is paid until the shuttle leaves CentCom with it, and the screen says so. A card with Cargo access may have Cargo's budget pay; anybody else pays out of their own account, a tenth more. Only the market clears the order, not the supply console. Sheets that have sold out by the time the shuttle leaves don't come, and unlike in /tg/ aren't paid for.

**Selling:** sheets put on the cargo shuttle go for what they cost when it gets to CentCom. A stack used on the terminal becomes a **stock block**, which goes on the shuttle the same and locks the price in for three minutes. After that it is liquid: it follows the market. It changes colour halfway and again when it is liquid.

**Trade moves the price:** buying makes what is left dearer, and selling makes it cheaper, the more so the rarer it is.

The six new sheets come from the market only, until there is mining (§8), and nothing is made of them yet. Plasma isn't traded, as in /tg/.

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
| Ordering and approving away from the console | A head of staff's or a cargo technician's ID (`id-access.md` §6) |
| Department orders | A station computer and its app (`pda.md` §3), the ID card it goes by (`pda.md` §2), the department's rooms and radio channel (§3, §5) |
| Approval-pending notification | Cargo radio channel (`comms.md` §6) |
| Budget ledger | Same real-inspectable-transaction discipline as round config's admin log (`round-config.md` §5) and the AI's audit trail (`ai-cyborgs.md` §4) |
| Crate as physical object | Existing heavy-object move convention; tool-possession-as-gate for prying a wooden crate (`surgery.md` §7) |
| Crate label | Examine system (`examine.md` §5, §7): pack and orderer |
| Packing slip | A sheet of paper: printed, stamped, sent back on the shuttle (§4, §5) |
| Secure crate | An access check (`id-access.md` §6), or the buyer's ID |
| Cargo shuttle | Shuttle framework (`shuttles.md` §10); the cargo dock a mapper marks (`creative-mode.md`) |
| Manual shuttle hijack | Existing helm/collision model (`shuttles.md` §6, §9) |
| Export appraisal / pricing | §7's price table, paid at CentCom and read by the universal scanner; exact values a balancing pass |
| A barcode's cut | The seller's bank account (`economy.md` §3); wrapped parcels (`disposal.md` §4) |
| The budget itself, payroll, department and private orders | `economy.md` §3, §4, §6 |
| Mining ore as sellable/sourced good | Future mining doc; material silo (`crafting.md` §5) as the alternate destination |

## 11. Worked examples

**A — Routine order:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | Cargo tech browses the catalog, picks a medical resupply pack | Console shows manifest and cost before confirming |
| 2 | The order goes in the cart, and the tech presses Call shuttle | The ledger logs the order; the requisition form prints |
| 3 | Five seconds later the shuttle leaves CentCom | The budget pays for the cart |
| 4 | A minute later it docks at the bay | The crate stands on its deck with its packing slip taped on; the label reads via examine |
| 5 | The tech drags it out, checks it against the slip and stamps that APPROVED | The slip goes back aboard, with whatever is to be sold |

**B — A crew request:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer files a request for a bulk armor-plate shipment at a request console, with a reason | Budget isn't touched yet; the request sits pending and the cargo channel hears about it |
| 2 | The cargo tech weighs it against what's left in the budget, and asks the engineer over the radio whether half will do | Nothing changes until someone at the ordering console decides |
| 3 | The tech approves it at the console | It goes in the cart; ledger logs both the request and the approval, with both names attached |
| 4 | The crate arrives as in example A | The tech takes it to Engineering, or the engineer collects it |

**C — Selling salvage:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer clears spare plating from a maintenance job, wraps it, and has Cargo stick the engineer's barcode on it | The tech puts it aboard the shuttle beside three empty crates |
| 2 | The tech presses Send to CentCom | The hatch shuts after five seconds and the shuttle is gone. What is in the cart by then comes with the next trip |
| 3 | A minute later it is at CentCom | "Sold: crates (3) for 600" and "Sold: steel sheets (20) for 98, 49 of it to the crew on its barcode": real lines, not a background tick. The engineer's account gets the 49 |
| 4 | The console shows CentCom's message | What came in, and what each was worth. The tech can call the shuttle again |

**D — A department's free order:**

| Step | What happens | Cargo state |
|---|---|---|
| 1 | An engineer wearing their ID sits down at Engineering's computer and orders an Engineering toolkit | Free. Supply hears of it, and Engineering waits 8 minutes for its next order |
| 2 | The crate comes on the cargo shuttle, locked until delivery | The tech drags it to Engineering |
| 3 | It is opened in there | The lock sparks and burns out, and the ledger gains 504 credits: "Order #7: Engineering toolkit, brought to Engineering" |

## 12. Out of scope for this pass

- Stealing the cargo shuttle
- /tg/'s express console and its drop pods
- The mining/ore-extraction system itself (§8) — a separate, larger pass
- Exact catalog contents and prices (a balancing pass, not a design decision)
- Tuning export prices away from /tg/'s, and its custom vending machines (§7)
- Black-market or antag-specific ordering variants (a gamemode-specific extension, not a base mechanic)
- Persistence of the budget across rounds — server meta layer (`persistence-save.md` §4)
- Full server-side transaction logging beyond the console's own ledger tab (server logging, cross-cutting infra)

