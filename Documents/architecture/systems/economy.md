> Code paths: Assets/Scripts/SS3D/Systems/Economy/, Assets/Scripts/SS3D/UI/MachineInterface/VendingBuyer.cs
> Entry points: EconomySubSystem, StationBank, VendorPricing
> Status: partial
> Verified: 07120be5b — 2026-12-21

# Economy

## Overview

The first pass of [economy.md](../../design/economy.md) (§2–§6), on /tg/'s numbers:
- **Accounts:** a job opens one at spawn or late join, with five paychecks of starting money. The holder is told its number. A role with no paying department (Operative) gets none.
- **Budgets and pay:** seven department budgets. Every five minutes of round time each gets the grant and pays one paycheck per account; the first payout follows the round-start spawns. Whoever carries the card hears the payday, the refusal and every debit.
- **Vending:** choosing an item charges the account behind the presented ID; see [machine-interface](machine-interface.md).
- **Cargo:** the console spends the Cargo budget, another department's for a request charged to it, or the buyer's own account; see [cargo](cargo.md).
- **Balance:** examining an ID card shows its account's balance and its paying department's budget.

Cash on a card: `Cargo/Mail/SpaceCash.cs`, the bills that come in the mail ([cargo](cargo.md)), deposits through `ServerCredit`. `DeviceSlots` takes any `ICash` for the card in a PDA or computer.

Not built: withdrawing and holochips (so a card that can't cover a price simply buys nothing), the account console (multipliers, advances, purchase log), and any admin correction.

## Start here

- `Assets/Scripts/SS3D/Systems/Economy/StationBank.cs`: the rules, plain C#: budgets, accounts, `PayOut`, `TrySpend`, `TryPay` (money that leaves the station, as a private cargo order's), `Credit` (a payment from off-station, as an export barcode's cut), `Reset`. `DepartmentBudget` and `BankAccount` are its parts; only the bank moves an account's money.
- `EconomyRules.cs` (grades, grant, interval, paycheck arithmetic) and `VendorPricing.cs` (shelf price by tier, the staff discount).
- `EconomySubSystem.cs`: on the `NetworkSystemsHub` prefab (`Editor/EconomyHubRecipe.cs`, **SS3D → Economy → Add Economy To Network Hub**). Server: `ServerOpenAccount`, `ServerChangeJob`, `ServerTryCharge`, `ServerRunPayout`, `Bank`. Client and server: `TryGetBudget`.
- `RoleData.PayGrade` / `PayDepartment` (`Assets/Content/Data/Roles/`): who pays a job and how much. `RoleSubSystem` opens the account beside the crew record and moves it on an admin job change.
- `IDCard.PayDepartment` / `AccountBalance`: what a client knows of an account, read by `IdentificationCardExaminable`.

## Extension points

- **A new job:** set the two fields on its `RoleData` (/tg/'s `paycheck` and `paycheck_department`; `None` for no account).
- **Charging for something:** resolve the presented ID (`AccessCredentialResolver.TryResolveBoundRecord`), then `ServerTryCharge(record, price, earningDepartment, what)`; it moves nothing when it returns false.
- **Spending a budget from its own ledger** (as cargo does): `DepartmentBudget.Adjust`, and read `Lines` for what the bank moved. `Post` is the bank's side.

## Pitfalls

- **A card shows only what was pushed to it.** The balance reaches the cards bound when the account changes (`IdAccessSubSystem.CardsBoundTo`). A card bound to a record afterwards shows nothing until the next change.
- **Cargo starts at 0** and has no balance until the first payout. A test that orders sets the budget first (`CargoScenarios.FundCargo`).
- **Balances are visible to any client that can see the card:** they are SyncVars on it. Examine is the only place the game shows them.

## Tests

- EditMode `EconomyTests`: starting money and paydays by grade, budgets, grants before pay, a short budget, purchases, job change, reset, vendor prices.
- PlayMode `VendingScenarios`: a card without an account buys nothing; the price moves from the account to the vendor's budget, once.

## Depends on / Used by

- **Depends on:** [id-access](id-access.md) (crew records, ID cards), [rounds-lobby](rounds-lobby.md) (round clock, round-start spawns), [chat-audio-screens](chat-audio-screens.md) (private feed lines).
- **Used by:** [gamemodes-roles-traits](gamemodes-roles-traits.md) (jobs), [machine-interface](machine-interface.md) (vendors), [cargo](cargo.md), [examine](examine.md).

## Related docs

- Design (read-only): [economy.md](../../design/economy.md)
- Catalog: [expected-content-station.md](../../milestones/expected-content-station.md) AST13–AST15, HOP6
