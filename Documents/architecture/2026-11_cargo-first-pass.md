> Implements: [cargo.md](../design/cargo.md) §2–§5 first pass (ordering console, approval gating, ledger, crates)
> Touches systems: cargo (new), machine-interface, comms, id-access, inventory, examine, construction (crowbar check)
> Status: in-progress

**Progress:** built, and since then the cart, department and private orders, exports, bounties and the cargo shuttle ([cargo](systems/cargo.md) is current). Open: the cargo shuttle hasn't been flown in a full test run or checked by hand in multiplayer; `classic-ministation` has no cargo bay. Serves [crew-life.md](../milestones/crew-life.md) L4.

# Cargo, first pass

## Goal

A cargo technician orders a supply pack at the console. Under the approval threshold it's paid for at once; over it, it waits for a Command ID at the console. After a delay the crate arrives on the cargo pad. Its contents are listed on the packing slip taped to it. It opens by hand, with a crowbar if it's wooden, or with an ID if it's secure (D8). Every credit that moves is a line on the console's ledger, including the bank's periodic grant. A pending order is announced on the Supply channel.

PDA notifications and hand trucks are later passes. Exports came in 2026-12 ([cargo](systems/cargo.md)).

## Decisions

- **D1 — One shared ledger, no new subsystem.** `CargoLedger.Shared` is plain C#, reset when the round id changes (the same round-keyed shape as `UplinkSquadStock`). The console's server `Update` drives it, so the first pass adds nothing to `NetworkSystemsHub`. With two consoles, both tick the same ledger; `Tick` is idempotent per round second. The cargo shuttle (`CargoShuttleSubSystem`) reads the same one.
- **D2 — Stipends are posted when they fall due.** `Tick` posts every stipend due by now as its own line, stamped with the second it fell due (§4: "a real ledger entry at the moment it happens"), so a quiet console can't skip or double one.
  **Superseded 2026-12-21:** the bank pays the grant and payroll, and `Tick` copies its lines onto the ledger ([economy](systems/economy.md)).
- **D3 — Cost moves on approval.** An order at or under the threshold is approved and paid at once. Over it, the order is a zero-credit "awaiting approval" line until someone approves it (deducts now, with the approver's name) or denies it (costs nothing). A refused order never appears on the ledger.
- **D4 — Approval access is on the catalog asset.** `SupplyCatalog.ApprovalAccess` defaults to Command (Head of Staff, §3), because there's no Quartermaster job yet. The server checks the actor's ID through `IdAccessSubSystem.CheckAccess` when Approve or Deny arrives. Ordering isn't gated (§3 gates approval only). *Superseded 2026-12-30:* the Cargo jobs exist, so `ApprovalAccess` is Cargo, it gates ordering too, and the threshold is gone. *Superseded again 2027-01-01:* there is no approval access; whoever is at the console orders, as in /tg/ ([cargo](systems/cargo.md)).
  **Design changed 2026-12-01:** `cargo.md` §3 now follows /tg/: no approval threshold and no Command sign-off; the ordering console (with no ID since 2027-01-01, as in /tg/) approves and the crew files requests. The code still implements D4 until a follow-up changes it.
- **D5 — The crate is a heavy Item.** It's spawned with `ItemSubSystem.SpawnItemAtRest` and is too heavy to lift, like the Syndicate bomb. It carries `Draggable`, so it moves the way other heavy items do.
  **Superseded 2026-12-16:** the crate is furniture, a tile object that is dragged and never picked up ([cargo map](systems/cargo.md)).
- **D6 — Delivery point.** Crates arrive on the nearest `CargoPad` to the console, or in front of the console when the map has no pad.
  **Superseded 2027-01-01:** they come on the cargo shuttle.
- **D7 — Catalog content is data.** Packs, prices, the threshold and the delivery delay live on `SupplyCatalog.asset` (§12: a balancing pass, not code).
- **D8 — How a crate opens follows tgstation, not a crowbar for every crate.** Eiko asked for tg's behaviour, and cargo.md §5 now says the same:
  - an ordinary crate's lid comes off by hand;
  - a wooden crate (tg's large crate) is nailed shut and needs a crowbar;
  - a secure crate (the lock topper, or a Personal, Plasma, Security or Weapons lid) opens for the orderer's ID (tg's account-locked crates) or an ID with the pack's lock access (tg's `access`).
  
  Because the orderer can open their own secure crate, both weapons packs sit over the approval threshold, so a weapons crate always needs Command's approval first.
- **D9 — The pack picks the crate's style**, as tg's `crate_type` does. 14 styles from Eiko's crates.blend. Every pack ships in the one-tile (small) model for now; the large models are exported for later.

## Key files

- `Assets/Scripts/SS3D/Systems/Cargo/`: `SupplyPack`, `SupplyCatalog`, `CargoLedger` (rules, orders, ledger), `SupplyManifest`, `SupplyCrate`
- `Assets/Scripts/SS3D/Systems/Cargo/CargoConsole.cs`, which replaced the console's own machine screen on 2027-01-01 ([cargo](systems/cargo.md))
- `CommsSubSystem.SendDeviceRadio`: a station device speaking on a department channel
- Tests: EditMode `CargoLedgerTests`, `CargoConsoleTests`

## Follow-on

- Approval as designed (§3): Cargo access at the console, no threshold, crew requests
- PDA approval chip (§3), once the PDA exists
