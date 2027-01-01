> Code paths: Assets/Scripts/SS3D/Systems/Cargo/, Assets/Scripts/SS3D/UI/MachineInterface/CargoConsole*, Assets/Content/Data/Cargo/
> Entry points: CargoConsoleController, CargoLedger, SupplyCatalog, SupplyCrate, SupplyCrateSpawner, SupplyCrateStyle, CargoPad, ExportCatalog, ExportSale, UniversalScanner
> Status: partial
> Verified: cd2155173 — 2026-12-31

# Cargo

## Overview

The first pass of [cargo.md](../../design/cargo.md) (§2–§5, §7):
- **Ordering:** a supply ordering console sells catalog packs against the Cargo budget ([economy](economy.md)). A Cargo ID orders at once; anyone else's order waits for Cargo's approval.
- **Ledger:** every credit that moves is a ledger line, the bank's grant and payroll included.
- **Delivery:** approved orders arrive after a delay as a crate on the nearest free cargo pad, in the style its pack names. The crate is furniture: solid to walk into, dragged or shoved like a locker, never picked up. Examine reads "A medical crate. Too heavy to pick up.", then its label ("Medical supplies, ordered by Hector Duarte."), then how it opens. The contents aren't on the outside: they're on the packing slip taped to it, and can change.
- **Paperwork (the /tg/ manifest loop):** every crate carries a printed packing slip. About one slip in twenty is deliberately wrong, as on /tg/. Stamp it APPROVED if it matches the crate, DENIED if it doesn't, and hand it back at the console for credits; a bad stamp job costs. Most lids come off by hand; a wooden crate needs a crowbar; a secure crate opens for the orderer's ID or one with the pack's access.
- **Selling:** what stands on the export pads is sold from the console at /tg/'s prices, which fall with each one sold and recover. The universal scanner reads those prices, and sticks barcodes on parcels that pay their owner a part.

Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md). The cargo shuttle is a later pass.

**Who orders and who approves (cargo.md §3).** A Cargo ID (`SupplyCatalog.ApprovalAccess`) spends the budget: its order at the console is paid and on its way at once, whatever it costs. Anyone else's order at the console, and every order from the PDA's Supply requests app (`Assets/Scripts/SS3D/Systems/Cargo/SupplyRequestsApp.cs`, [computers](computers.md)), waits as a request that costs nothing until a Cargo ID approves or denies it. There is no cost limit and no Command sign-off, as on /tg/.

**Who pays, why, and for whom (cargo.md §3, economy.md §6).** `Assets/Scripts/SS3D/Systems/Cargo/`:
- `CargoLedger.Payments.cs`: `TryBuy` (a private purchase: 1.1 times the price, of which Cargo's budget gets the tenth), the department a request is charged to (`CargoOrder.ChargedTo`, taken by `TryApprove`), and the recipient. A recipient's name or account number that `StationBank.Find` knows is that person, so their ID opens the crate. `CleanWords` takes markup out of everything a player types into an order.
- `CargoCustomer.cs`: whoever is ordering, by their card: access, account, and the department that pays them. The console and the PDA app both go through it.
- `CrateShipment.cs`: what an order puts on its crate: label, slip, and whose ID the lock answers to. `SupplyCrate.ServerPack` takes one.

**Department orders (cargo.md §3).** A department's computer orders its packs free, by the card in it. `Assets/Scripts/SS3D/Systems/Cargo/`:
- `CargoLedger.Departments.cs`: the rules. /tg/'s sums for the wait and Cargo's reward, one wait per department, cancelling. A pack says whose it is (`SupplyPack.Department`; None for Cargo only).
- `DepartmentConsole.cs`, on `StationComputer.prefab`: the mapper's *Department* setting ([computers](computers.md)), chosen in the map editor's Settings panel by clicking the placed computer with Select. It installs the app and makes it the one that is up when the computer is turned on.
- `DepartmentOrdersApp.cs`, `DepartmentOrdersReport.cs`, and `UI/Computers/Views/DepartmentOrdersView.cs`: the app. It reads `ComputerDevice.Access`, so only the card in the slot counts.
- `CrateDeliveryLock.cs`, on the crate: asked by `SupplyCrate.ServerOpen` before any lid comes off, and by `ExportSale`. A room is the department's by its area's department tag (`AreaRecord.ParentTag`).

**Civilian bounties (cargo.md §7a).** `Assets/Scripts/SS3D/Systems/Cargo/Bounties/`:
- `BountyBoard.cs`, `Bounty.cs`: the rules, plain C#. Who is offered what, the waits, the station's list, what is shipped, a patrol's metres. `BountyCatalog.cs` with `Assets/Content/Data/Cargo/BountyCatalog.asset`: the table, and which job gets which list. A row marked *found only* is drawn only while the round has enough of its goods (`BountySubSystem.IsAboard`).
- `BountySubSystem.cs`, on the hub: this round's board. It fills the station's list, follows patrols, makes cubes, and adds the bounty to an ID card's examine text. A bounty belongs to the crew record, not to the card.
- `BountyTerminal.cs`, on `StationComputer.prefab`: the mapper's *Bounty terminal* setting. `BountiesApp.cs`, `BountiesReport.cs` and `UI/Computers/Views/BountiesView.cs`: its app. `BountySheet.cs`: the printout.
- `BountyPad.cs`, `BountyShipment.cs`: what stands on the pad and what of it a bounty wants. `BountyCube.cs`: the reward; `ExportAppraiser` asks it for its price and cuts before the price table.
- The pad and the cube are stand-ins built by `Systems/Cargo/Editor/BountySetup.cs` (`BountySetup.SetupAll`), which also seeds the table once.

**The jobs.** Cargo Technician and Quartermaster ([gamemodes-roles-traits](gamemodes-roles-traits.md)). The `disposaltest` station has a small bay and a Quartermaster's office to try them in, with a photocopier and a hand labeler ([paper](paper.md)). South of the hall is one open room with Security's, Engineering's, Medical's, Science's and Service's computers. Its floor is five rooms without walls between them, so each department's crates open on its own colour only. A delivery chute in the bay sends a wrapped, tagged crate to the outlet beside its department's computer ([disposal](disposal.md)): Security, Engineering, Medbay, Research and Bar are the tags; the rest comes out at the room's east end.

## Start here

- `Assets/Scripts/SS3D/Systems/Cargo/CargoLedger.cs`: the rules, plain C#.
  - Covers orders (Pending → Approved → Delivered, or Denied) and ledger lines. The money is a `DepartmentBudget` handed to `Sync`; the ledger copies the lines the bank posted on it (grant, payroll) in the order the money moved.
  - One `Shared` instance per server, reset when the round id changes.
  - `Tick(roundSeconds)` copies the bank's new lines and returns orders due on the pad.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCatalog.cs` and `SupplyPack.cs`: the catalog asset. It holds the packs, the access that orders and approves, and the delivery delay.
- `Assets/Content/Data/Cargo/SupplyCatalog.asset`: the shipped catalog (13 packs). Balancing data: edit the asset. `SupplyCatalogSetup` only seeds it when it is missing; nothing rebuilds an existing one.
- `Assets/Scripts/SS3D/UI/MachineInterface/CargoConsoleController.cs`: the console (machine interface).
  - Control ids: `Order`, `OrderForDepartment` and `Buy` (pack index, with the reason or the recipient as text: `ApplyTextControl`), `Approve` / `Deny` (order id), `SendExports`.
  - Each viewer's snapshot is their own: whether they order or ask, and which department and account they can have pay.
  - `Order`, `Approve` and `Deny` check the actor's ID with `IdAccessSubSystem.CheckAccess`; an order without the access becomes a request.
  - Its server `Update` ticks the ledger and stands due crates.
  - A pending order is announced on the Supply channel (`CommsSubSystem.SendDeviceRadio`), heard on the headsets that carry it ([comms.md](../../design/comms.md) §6).
- `CargoConsoleSnapshot` / `Serializer` / `SnapshotMapper` / `ViewModel` and `Bindings/CargoConsoleBinder.cs`; `Templates/CargoConsoleInterface.uxml/.uss`: the panel, with Catalog, Orders, Exports and Ledger tabs.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrate.cs`: the crate. `ServerAdminSetLocked` locks or unlocks a closed secure crate without an ID (the [admin inspector](admin-inspector.md)).
  - A tile object with storage, gated by `IStorageAccessGate` until it's opened. One prefab (`Furniture/Storage/Crates`), the one-tile crate; the large models are exported but not built into a crate yet.
  - Its look is a SyncVar style (`SupplyCrateStyle`, 14 of Eiko's crate models) and a `secure` flag that swaps in the lid with the lock topper. `SupplyCrateLook[]` on the prefab holds each style's meshes.
  - The root keeps the solid box (Default layer) on a kinematic body, with a `Draggable`; the body is drawn by a `Body` child pivoted at its base, with the lid and the contents preview under it, so the crate can squash and stretch.
  - Interactions: Open crate (by hand), Pry open (wooden crates only, crowbar, 1.5 s), Unlock / Lock (secure crates, an ID the lock accepts), Close crate. Closing leaves the lock as it was.
  - `ServerAcceptsId`: the crew record of the orderer or of whom it is for (`CrateShipment.Opener`; a crate locked to a department gets none when the person who ordered it also approved it, `CargoOrder.OrdererMayUnlock`, or Cargo could order guns and open them), or `CheckAccess` against the pack's lock access. A secure crate with neither (placed from the map editor) takes any ID.
  - Presentation, client only: the lid stretches up and vanishes when opened, while the crate squashes, stretches after it and springs back; closing drops the lid back on and both squash before settling (DOTween on the `Body` and lid pivots). The topper's lights are red lit while locked and green lit once unlocked. An open crate that holds something shows Eiko's packing chips (a `Packing` child of `Body`) with scaled-down copies of up to three different items nestled in them (`SupplyCrateContentsPreview`, from `ItemMeshCopy`); an empty one shows neither.
  - Examine (`ExamineCargoKeys`): `Describe` (an `IExamineDescriptionProvider`) names the style in the description; `AppendSections` adds the label (pack name, and orderer, buyer or recipient if any) and the lock or lid state. Never the contents or the order number.
  - **Packing slip:** `ServerPack` also tapes a sheet of paper (`_packingSlip`, the Paper item) to the outside of the crate (`_slipMount`, a [paper](paper.md) `PaperMount` on the body's front face, moved to fit each style), printed by the server with `PackingSlip.Build` ([paper](paper.md)): order number, pack, cost, orderer, approver, crate, shift time, a checklist of the contents, a notes area and a box to stamp. With `PackingSlipAudit.ErrorChance` (1 in 20, /tg/'s rate) the slip is wrong (`ManifestError`): an item it lists was never packed, or it names a decoy pack or orderer instead of the crate label's. The contents preview and the packing chips ignore the slip (`SupplyCrateContentsPreview.GoodsCount`): it's paperwork, not goods.
- `Assets/Scripts/SS3D/Systems/Cargo/PackingSlipAudit.cs`: the grading rules, plain C#. Only approval stamps (APPROVED, or the generic RECEIVED) and DENIED count; any number of the right one is a good job, one of the wrong one a bad job, neither is "stamp it first". A good job on a correct slip earns a tenth of the order (at least 25 cr); on a wrong slip, half the order back; a bad job costs a tenth (at least 25 cr). If the person it is for wrote or drew on the slip (signed for it), a good job earns a twentieth more (at least 15 cr).
- `Assets/Scripts/SS3D/Systems/Cargo/PackingSlipReceipts.cs`: the server's record of each slip (order, cost, real orderer, mistake). Stamping changes nothing by itself.
- **Getting the slip:** click the crate with an empty hand to tear the slip off (`PaperMounts`, above opening the crate), closed or locked. With the slip in hand a click opens the crate; sticking it back on is in the radial menu. A locked crate's contents can only be checked once its recipient opens it, so cargo delivers the crate with its slip, gets the recipient to open and check it (and sign: a bonus), then stamps.
- **Handing it back:** click the cargo console with the slip ("Hand in paperwork", above opening the console). `CargoConsoleController.ServerReturnPaperwork` grades it, posts the result (`CargoLedger.PostPaperwork`: the order becomes Received, or Disputed if it was denied), takes the slip, and tells the player at once: a line from the console in their feed with a beep (good) or the deny buzz (bad), and the same line on the console's screen. The ledger line names no one: a stamp can be stolen, and the paperwork can't tell. An order's paperwork settles once. A penalty takes what's left of the budget and never more, so the budget doesn't go below zero (orders and approvals already refuse what it can't cover). Who stamped a slip is kept on the server only (`NetworkedCanvas.ServerTryGetStamper`); admins can read every change to it with `paperlog` ([paper](paper.md)).
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrateStyle.cs`: the styles and their rules (`AlwaysSecure` for Personal, Plasma, Security and Weapons, whose lids carry the lock; `NeedsCrowbar` for Wooden, which never takes a lock).
- `Assets/Scripts/SS3D/Systems/Cargo/CargoPad.cs`: the delivery point.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrateSpawner.cs`: stands a crate on the map, one to a tile and never on a player (`FreeTile.IsFree`). A pack's furniture (the janitorial cart) goes in no crate: `ServerPack` has it stood on a free tile beside the crate (`ServerStandBeside`). A delivery takes the nearest pad with room, else a tile beside the nearest pad (or in front of the console without one). With none free the order stays due and the next tick tries again.
- **Selling**, all in `Assets/Scripts/SS3D/Systems/Cargo/`:
  - `ExportCatalog.cs` and `Assets/Content/Data/Cargo/ExportCatalog.asset`: the price table. A row has a price, how it counts (`ExportMeasure`: each, by the piece, by whole sheets of a material, a tank's fill, food, crates), how much each sale takes off and how long it takes to recover. The first row that pays for a thing buys it. `ExportCatalogSetup` only seeds it when it is missing.
  - `ExportMarket.cs`: how far each price has fallen this round, worked out from the round clock when asked. `Copy()` is for quotes.
  - `ExportAppraiser.cs`: what a thing and everything in it sells for (an `ExportReport`), used by both the pad and the scanner, so they agree.
  - `ExportPad.cs`: a trigger over the pad, read through the trash room's `MachineSpot`. `ExportSale.cs`: gathers all pads, refuses what may never be sent, sells, pays the barcodes and sets down what nobody buys.
  - `CargoConsoleController.ServerSendExports`: the button. The console looks at the pads once a second while someone has it open. Stamped slips on the pads are settled as if handed in.
  - `UniversalScanner.cs`: the hand tool, an `IAimedTool` and `IAimMarker` like the light replacer. Aimed, its scan outranks every other click; carried, it comes last. Its raised hold is the security pistol's, moved onto its handle, in `HeldItemPoses.asset`. Its barcode is `ISaleTagged` ([disposal](disposal.md)) on `Parcel` and `FurnitureParcel`; the cut goes to the account through `EconomySubSystem.ServerCredit` ([economy](economy.md)).
- Recipes: `Assets/Scripts/SS3D/Systems/Cargo/Editor/CargoContentPrefabRecipes.cs` (**SS3D → Cargo → Run Content Prefab Recipes**, batch `RunAllBatch`). It builds the catalog, export prices, crate, pads, universal scanner and console prefabs, and their Items database and map-editor registration (the crate and the pad are tile objects). Crate art comes from `Tools/export_cargo.py` (Eiko's `crates.blend`, to go to SS3D-Art): every style's body, lid and secure lid in both sizes (only the small ones are used), and the packing chips. The console is Eiko's retro Cargo Computer (`ClassicComputers.fbx`, exported from `ClassicComputers.blend` by `Tools/export_classic_computers.py`). Its screen plays `Art/Videos/Consoles/ConsoleSupply.webm` through [furniture](furniture.md)'s `MachineScreenVideo`.

## Extension points

- **New packs or prices:** edit `SupplyCatalog.asset`. Every pack's contents must be real items (`SupplyCatalog.Validate`, checked in `CargoScenarios`). Each pack picks its crate style and whether it ships secure.
- **A pack a department may have free:** set its *Department* in the catalog asset.
- **A pack that brings a creature:** put its NPC prefab in the pack's *Creature* (`SupplyPack.Creature`). Such a pack may have no items. `SupplyCrate` has `SupplyCrateSpawner.ServerSpawnBeside` set it down next to the crate, and the manifest counts it. The MULEbot crate is the one example ([bots](bots.md)).
- **A new bounty:** add a row to `BountyCatalog.asset` (`BountyCatalog.Validate`). Its goods must be items, or furniture that can be dragged: nothing else gets onto the pad. Tick *Found only* when nobody can make or buy them.
- **A new export:** add a row to `ExportCatalog.asset`. A thing may be in only one row (`ExportCatalog.Validate`). Then check no pack turns a profit (`ExportTests`).
- **A new crate style:** add the model to the blend, the name to `STYLES` in `export_cargo.py` and to `SupplyCrateStyle`, then rerun the export and the recipes.
- **The cargo shuttle:** move `CargoLedger.Shared` and the tick into a `CargoSubSystem`, and have the shuttle take approved orders instead of the pad (cargo.md §6).

## Pitfalls

- **The crate is on `FurnitureTop`, not `FurnitureBase`.** The cargo pad fills the pad tile's `FurnitureBase` slot. `FurnitureStacking` still keeps the crate out of solid furniture on the other layer, and `NpcFootprints` blocks creatures with it from where it stands. It is `indestructible`: a damageable one would need to spill its contents (`LockerSpill`).
- **A tile object stays registered where it was placed until something moves it.** `DragTileFollower` registers the crate where it is let go or stops sliding (`Draggable.ServerCameToRest`), which frees the pad and keeps a saved map right. If that tile is taken it stays registered on the old one.
- **Maps saved before schema 5 list crates as items.** `ItemToFurnitureMigration` places each on its tile, or the nearest free one, with its contents.
- **A pack may never sell back for more than it costs.** `ExportTests.NoPack_SellsBackForMoreThanItCosts` counts the contents, what they come filled with, the crate and the slip's reward. Raise the pack's price in the asset and in `SupplyCatalogSetup`.
- **Run All strips parts from shipped prefabs.** It rebuilds the crate, cargo pad, console and trash room prefabs without what later passes added (teardown, damage, stock parts). Run the one setup you changed (`ExportPadSetup.SetupAll`), or restore the others from git.
- **A sold thing is gone at the end of the frame, not at once.** The console forgets what it saw on the pads after a sale and looks again on the next one, or it would quote sold goods.
- **The ledger keeps the first catalog it saw for a round.** To swap catalogs in a test, call `CargoLedger.Shared.Sync(<other round>, null, null)` first (`CargoScenarios` does).
- **The budget starts a shift at 0** and receives its first grant after the round-start spawns. A test that orders sets the budget first (`CargoScenarios.FundCargo`).
- **Shape keys in SS3D-Art parts:** a mesh with shape keys imports into Unity as a `SkinnedMeshRenderer`, and `ImportedItemPrefab.BakeMesh` then finds no `MeshFilter` ("Sequence contains no matching element"). Blender also ignores vertex positions written under shape keys. Both export scripts clear them before baking.
- **Secure lids in the blend are modelled beside their crates.** The export centres each one on its lid; the Unity recipe then rebases every lid on its base centre, so the pop and squash scale from where the lid sits.
- **The contents preview copies an item's renderers, so it must skip the hover outline shells.** `InteractionOutlineView` adds them as child renderers of a hovered item (disabled until shown). The preview leaves out any renderer with `SelectionRenderingLayers.ExcludeFromSelectionPick`, or the copies draw green.
- **`SupplyCrate` must not name anything `Owner`:** `NetworkBehaviour.Owner` is FishNet's connection owner. The orderer is `OrdererRecord`.
- **Folder cycles:** Cargo must not reference StructuralDamage (it already depends on Furniture and others), nor anything that depends on Cargo. `SystemsFolderCycleTests` ratchets the pair count.

## Tests

- EditMode:
  - `CargoLedgerTests`: ordering with and without the access, for a department's money, privately and for somebody else, approval and denial, whose ID opens a locked crate, overspending, the bank's lines, round reset, manifest text.
  - `ComputerAppTests.ADepartmentsOrders_ArriveWhole`: the department orders app's bytes. Its rules are in `CargoLedgerTests`.
  - `BountyTests`: the shipped table, offers and waits, patrols, the station's list, the app's bytes.
  - `CargoConsoleTests`: serializer round trip and caps, mapper.
  - `ExportTests`: falling and recovering prices, quotes, ledger lines and cuts, the shipped price table, and no pack sold back at a profit.
  - `CargoJobsTests`: the two jobs' slots, pay, access and clothes.
- PlayMode `CargoBayScenarios`: a Cargo Technician starts in `disposaltest`'s powered bay, and their ID opens it, not the office, and orders a crate. Engineering's computer takes a free order by its card only, and the crate opens in Engineering, where it pays Cargo. A wrapped crate down the bay's chute comes out at each department it is tagged for in turn.
- PlayMode `ExportScenarios`: a crate with goods and a barcoded parcel sold off the pads: refused without a Cargo ID or with somebody on a pad, paid as the scanner quoted, the barcode's owner paid, and the unsold mop left behind.
- PlayMode `CargoScenarios`:
  - order → crate on the pad in its pack's style → manifest → opens by hand → shows its contents → closes;
  - a crate stops a walking body; dragged off its pad it leaves the pad free; an old item entry loads as furniture;
  - a delivery goes beside someone standing on the pad; a body that starts inside a crate walks out;
  - a wooden crate refuses a bare hand and pries open with a crowbar;
  - a secure crate refuses no ID and a stranger's, unlocks for the orderer (green light), locks again, and unlocks for an ID with the department's access;
  - an order without a Cargo ID waits → refused without an ID → approved with a Cargo ID → delivered; Cargo's own order of a locked crate doesn't open to the ID that ordered it;
  - the crate carries a printed packing slip for its order; stamped APPROVED and handed in at the console, it earns its reward on the ledger, naming no one.

## Depends on / Used by

- **Depends on:** [economy](economy.md) (the budget), [machine-interface](machine-interface.md), [id-access](id-access.md), [inventory](inventory.md), [examine](examine.md), [chat-audio-screens](chat-audio-screens.md) (Supply radio), construction (`ConstructionTool` crowbar check), [electricity](electricity.md) (console power).
- **Uses:** [paper](paper.md) for the packing slip (`PackingSlip`, `NetworkedCanvas.ServerPrint`, `NetworkedCanvas.ServerFlagSet`).
- **Uses for selling:** [disposal](disposal.md) (parcels, `MachineSpot`), [atmospherics](atmospherics.md) (canisters), [substances](substances.md) (tanks).
- **Used by:** nothing yet. The cargo shuttle will be.

## Related docs

- Design (read-only): [cargo.md](../../design/cargo.md)
- Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md)
- Milestone: [crew-life.md](../../milestones/crew-life.md) L4
