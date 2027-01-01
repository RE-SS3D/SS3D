# Economy — design document

> Status: active

Credits, salaries and what they buy. `cargo.md` already runs a budget and `id-access.md` already asks for an ID at a vending machine, but neither says who has money, where it comes from or what a soda costs. This doc does. /tg/station is the spec, and its numbers are the ones a player there actually receives, which are not the ones its pay grades suggest (§4).

## 1. Design philosophy

- **Money ties a job to a department.** Pay comes out of the budget of the department you work for, so a department that spends too much can stop paying its own people. That serves `vision.md` §2's first pillar, a job for everyone on a station that runs.
- **A balance is a record; cash is an object.** Money sits in an account and is reached with an ID card. Once withdrawn it is a thing in the world that can be pocketed, dropped, handed over or taken (`vision.md` §2, pillar 5). Either way it gives an antagonist something to want (pillar 3).
- **Every credit that moves has a reason.** `cargo.md` §1 already rules this for the cargo budget, and it holds for every account: a grant, a payday, a purchase, a deposit or an admin's correction is a line in that account's history. Nothing quietly changes. The people concerned are told as it happens, on /tg/'s model: whoever carries a card hears its account's money move.

## 2. Accounts

Every crew member who takes a job gets a bank account, at round start or on joining late. The account belongs to their crew record (`id-access.md` §2) and has a number, a holder's name, a balance and a history. The holder is told the number when they join. Anyone without a job, such as a Nuclear Operative, has none.

**The account holds the money; the card spends it.** Whoever presents an ID (`id-access.md` §3) spends what is behind it. A stolen card spends its owner's money, the same rule that already lets it open their doors (`id-access.md` §9). There is no freeze, as on /tg/: get the card back, or don't leave money in the account.

**Who sees a balance.** Examining an ID card itself, held or lying in front of you, shows the holder's name and balance and the balance of the department that pays them (/tg/'s `code/game/objects/items/cards_ids.dm`). Examining a person wearing it does not: the card's face still shows only name, job and department color (`id-access.md` §3).

## 3. Department budgets

There are seven, as on /tg/ (`code/controllers/subsystem/economy.dm`):

| Budget | At round start |
|---|---|
| Civilian, Engineering, Science, Medical, Service, Security | 4,999 each |
| Cargo | 0 |

**Every five minutes each budget receives 500**, Cargo's included, and salaries are paid out of them straight after. The first time is as the round starts, so Cargo is empty only for a moment. Command has no budget: a head of staff is paid by a department (§4). A budget never goes below zero.

## 4. Salaries

A job has a pay grade and a paying department.

| Job | Grade | Paid by |
|---|---|---|
| Assistant | Assistant | Civilian |
| Security Officer | Crew | Security |
| Station Engineer | Crew | Engineering |
| Medical Doctor | Crew | Medical |
| Cargo Technician | Crew | Cargo |
| Janitor | Crew | Service |
| Captain | Head | Security |

Every later job takes /tg/'s grade and department (`code/modules/jobs/job_types/`): heads of staff are the Head grade, the Head of Personnel is paid by Service and the Quartermaster by Cargo.

What a crew member receives:

| Grade | Starting money | Each payday |
|---|---|---|
| Assistant | 137 | 27 |
| Crew | 275 | 50 |
| Head | 550 | 50 |

Those amounts come from /tg/'s rules (`code/modules/economy/account.dm`, `payday`):

- A paycheck is the grade's 25, 50 or 100 times the account's pay multiplier, rounded down. The multiplier starts at 1.1, /tg/'s figure for humans.
- Starting money is five paychecks, created from nothing.
- A payday is one paycheck of at most 50, moved out of the paying department's budget. A head starts richer than the crew and then earns no faster. The first payday comes as the round starts, on top of the starting money.
- If the budget can't cover it, nothing is paid and the card says so. The pay is not owed later.
- An account is paid whether or not its holder is alive.

## 5. Vending machines

The ID a buyer reads at the screen (`id-access.md` §6) is the card that pays. The screen then shows its balance and each price as this buyer would pay it.

| Vendor | Standard | Premium | Earns for |
|---|---|---|---|
| Hot drinks | 25 | 50 | Service |
| Robust Softdrinks | 35 | 50 | Service |
| YouTool | 50 | 150 | Engineering |
| SecTech | 50 | 150 | Security |
| JaniDrobe | 50 | 80 | Service |
| Booze-O-Mat | 45 | 100 | Service |
| Getmore Chocolate Corp | 30 | 50 | Service |

These are the vendors' prices on /tg/ (`code/modules/vending/`). An item with a price of its own there keeps it: a soda can is 45, so each Robust Softdrinks soda is 45 and its canned air, on the premium shelf, 95. The JaniDrobe's galoshes are 150. Hot cocoa is 60. The Booze-O-Mat's wines and spirits are 55 a bottle, its ale and beer 50. The Getmore's space twinkies are 25 and its raisins 35.

- **Your own department's vendor is cheap.** Someone paid by the department a vendor earns for pays a fifth of the standard price, at least 1. Premium goods are never discounted, and the screen marks them in gold. The Captain gets the discount at every vendor (`code/modules/vending/vendor/inventory.dm`).
- **The money goes to that department's budget.**
- **What a vendor stocks** is its /tg/ counterpart's stock, for the items the game has: standard goods, premium goods, and contraband that shows only once the vendor's contraband wire is pulsed (`hacking-interface.md`). Hot drinks also sells a caffe latte, the Booze-O-Mat Original French wine, and the Getmore chocolate chip cookies, which /tg/'s do not. No job unlocks more items than another, as on /tg/. What differs by job is the price, and the access a whole machine may ask for (`id-access.md` §6).
- **The price is taken when the item is chosen.** What waits in the tray is paid for, so taking it costs nothing and needs no ID (`id-access.md` §6). With no free hand to take it, it is left standing on the floor before the slot, beside whatever already stands there, so an open drink isn't spilled. When the front is full it goes to the machine's sides, never past a wall or behind the machine.
- **Vendors throw out what they sell.** What you buy flies out of the tray onto the floor in front, and clicking it on the screen still puts it in your hand from there (owner, 2026-12-28). Anyone quicker can grab it first, and once somebody has picked it up it is off the screen for good. What rolled out of arm's reach can still be taken this way, up to 3 m from the slot, but not past a wall, window or closed door (owner, 2026-12-29). Hot Drinks and the Booze-O-Mat keep handing over their open drinks upright, and goods too big to throw, such as a push broom, wait in the tray. It has four places, and goods on the floor give up theirs to one that has to wait.
- **A card that can't cover the price** leaves the buyer's carried cash to pay all of it, with change as a holochip (§7). The two are never combined. The vendor still wants an ID, even from someone paying cash.
- **A hacked vendor.** Cutting the ID-scan wire lifts the access requirement, not the price: the card presented at the moment of buying pays. Stock thrown by the feed wire is not a sale and costs nothing.
- **Breaking the glass.** The Getmore, the Booze-O-Mat, the SecTech and the JaniDrobe show their goods behind glass. The hit that breaks the glass, a blast included, knocks one or two out in front, and so does every hit after it, even a punch too weak to dent the machine (owner, 2026-12-29), free to whoever picks them up; the rest stay on the shelves, for sale, until the machine itself is wrecked (owner, 2026-12-28). On /tg/ a broken vendor also drops part of its stock, but ruins the rest. Bottles smash on the floor. Contraband isn't on the shelves, so it doesn't fall out either.

## 6. Cargo

The Cargo budget is the budget `cargo.md` spends: its console, cart, ledger, paperwork and exports work as described there. It starts empty, lives on the grant (§3), paperwork and exports, and pays its own staff, so its ledger shows one payroll line each payday.

- **A request can be charged to a department.** Someone filing a request (`cargo.md` §3) may ask to pay from their own department's budget instead of Cargo's. It is still approved or denied, and the cost leaves that budget when it ships. A pack locked behind access the requester lacks can't be charged this way.
- **A head of staff spends their department's budget** on what they order or approve from their PDA or a computer, without asking Cargo (`cargo.md` §3).
- **Anyone can buy privately.** A pack bought with your own account costs 1.1 times its price and Cargo keeps the extra. It needs no approval: it goes straight in Cargo's cart, and the account is charged when it ships. A locked pack needs its access. Goodies (`cargo.md` §2) are sold this way only, at their plain price.
- **A department's free orders** (`cargo.md` §3) touch no budget but Cargo's: Central pays Cargo when the crate is opened in the department.
- **Paperwork and exports always pay Cargo**, whoever paid for the order.

The first two are /tg/'s (`code/modules/cargo/orderconsole.dm`, and `code/modules/shuttle/mobile_port/variants/supply.dm` for the extra Cargo keeps). Nobody pays before the order ships. An account or budget that can't cover it then leaves it in the cart, and a buyer is told.

Over a short shift the grant gives Cargo far less to spend than a station budget that started full, so exports (`cargo.md` §7) are what keep the department busy.

## 7. Cash

- **Withdraw** from an ID card in your hand, into a **holochip**: a small object whose value shows on examine, which can be split and merged.
- **Deposit** by using cash on an ID card: a holochip, space cash or coins go into that card's account. A PDA or computer with a card in it takes it too, for that card.
- **Space cash** is money found lying in the world, or in the mail (`cargo.md` §6a). A withdrawal never produces it. A bill is worth 50 to 1,000 credits.
- Cash has no owner. Whoever holds it can spend or deposit it.

There is no ATM: the card does both, as on /tg/ (`cards_ids.dm`, `code/game/objects/items/credit_holochip.dm`).

## 8. The account console

A console in the Head of Personnel's office lists every crew account with its job, balance and pay multiplier (`code/game/machinery/computer/accounting.dm`). From it:

- **Set a pay multiplier**, between 0.5 and 1.5, and the holder is told. The cap of §4 still applies, so a raise only changes an Assistant's pay, a cut changes an Assistant's or a crew member's, and neither moves a head's. That is /tg/'s behaviour.
- **Advance a paycheck**: paid now out of the department's budget, and the next payday is skipped. Up to three can be outstanding.
- **Read the purchase log.**

It asks for no ID of its own; the office door is the gate.

**A new job changes the pay.** Giving someone a different job changes their grade and paying department from the next payday. Adding or removing access levels alone (`id-access.md` §7) does not.

## 9. Worked examples

**A — An engineer's pay:**

| Step | What happens | Economy state |
|---|---|---|
| 1 | The round starts with five engineers | Each account opens with 275; Engineering holds 4,999 |
| 2 | The first grant and payday, moments later | Engineering takes 500 and pays 250, leaving 5,249; each engineer has 325 |
| 3 | An engineer buys a 50-credit tool at YouTool | They pay 10, which returns to Engineering; 315 left |
| 4 | A doctor buys the same tool | The doctor pays 50, and Engineering earns it |

**B — A stolen card:**

| Step | What happens | Economy state |
|---|---|---|
| 1 | A thief takes a downed officer's PDA, card inside | The thief can now spend the officer's money |
| 2 | The thief withdraws all of it | A holochip in the thief's hand; the officer's balance is 0 |
| 3 | Payday | 50 reaches the officer's account, and the thief, carrying the card, hears it |
| 4 | The officer gets the card back | The account is theirs again; the holochip stays the thief's |

**C — A department pays for its own order:**

| Step | What happens | Economy state |
|---|---|---|
| 1 | An engineer requests steel and asks for Engineering to pay | Pending; nothing is taken |
| 2 | The cargo tech approves it | Engineering is charged; the crate is due |
| 3 | The crate arrives, and its slip is stamped and handed in | The reward posts to Cargo |

## 10. Integration notes

| Economy element | Touches existing / needed system |
|---|---|
| Account on the crew record | `id-access.md` §2 |
| Presented ID as the paying card | `id-access.md` §3 |
| Vendor ID read and access | `id-access.md` §6 |
| Cargo budget, ledger, paperwork, exports | `cargo.md` §2–§7 |
| Jobs, late join | `lobby.md` §5 |
| Job change | `id-access.md` §7 |
| Vendor wires | `hacking-interface.md` |
| Balance on examine | `examine.md` §5 |
| Cash as a carried item | `inventory-storage.md` |
| An admin changing a balance | `admin-tools.md` |

## 11. Out of scope for this pass

- Rebalancing cargo pack and export prices against this income
- Fines, mail, coupons, gambling, crew-run vendors and medical kiosks
- Restocking vending machines, and the share of sales a machine holds for whoever restocks it
- The vault terminal that deposits into and drains the Cargo budget, and the Cargo budget card as something to steal
- Linking a blank card to an account by its number, which waits for replacement cards
- Market crashes and inflation: /tg/ moves vendor prices only during that event
- Debt, a round-end line naming the richest crew member, and money carried between rounds (`persistence-save.md` §4)
