> Code paths: Assets/Scripts/SS3D/Systems/Cargo/, Assets/Scripts/SS3D/UI/Computers/Views/, Assets/Content/Data/Cargo/
> Entry points: CargoConsole, SupplyRequestsApp, CargoLedger, SupplyCatalog, SupplyCrate, SupplyCrateSpawner, SupplyCrateStyle, CargoShuttleSubSystem, ExportCatalog, ExportSale, UniversalScanner
> Status: partial
> Verified: 6050d0d48 — 2027-01-01

# Cargo

## Overview

[cargo.md](../../design/cargo.md) §2–§7:
- **Ordering:** a supply ordering console sells catalog packs against the Cargo budget ([economy](economy.md)). They go in the cart, whoever is at it; what the crew ask for elsewhere waits for approval.
- **Ledger:** every credit that moves is a ledger line, the bank's grant and payroll included.
- **The cargo shuttle:** called from the console, it pays for the cart as it leaves CentCom and docks a minute later with a crate for each order, in the style its pack names. The crate is furniture: solid to walk into, dragged or shoved like a locker, never picked up. Examine reads "A medical crate. Too heavy to pick up.", then its label ("Medical supplies, ordered by Hector Duarte."), then how it opens. The contents aren't on the outside: they're on the packing slip taped to it, and can change.
- **Paperwork (the /tg/ manifest loop):** every crate carries a printed packing slip. Some slips are deliberately wrong, as on /tg/. Stamp it APPROVED if it matches the crate, DENIED if it doesn't, and send it back on the shuttle for credits; a bad stamp job costs. Most lids come off by hand; a wooden crate needs a crowbar; a secure crate opens for an ID with the pack's access, or its private buyer's.
- **Selling:** whatever is aboard when the shuttle gets back to CentCom is sold at /tg/'s prices, which fall with each one sold and recover. The universal scanner reads those prices, and sticks barcodes on parcels that pay their owner a part.

Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md).

**Who orders and who approves (cargo.md §3).** Whoever is at the ordering console does everything: `CargoConsole` checks only that it has power. From the Supply app elsewhere (`Assets/Scripts/SS3D/Systems/Cargo/SupplyRequestsApp.cs`, [computers](computers.md)) the crew's orders wait as requests, and a head of staff or a cargo technician (`CargoCustomer.HoldsBudget`: Command access and a department that pays them, or Cargo access and Cargo's pay; /tg/'s warden has no job here yet) orders, approves and empties the cart on that department's budget. `CargoCustomer.MayOrder` hides the packs a card may not order there.

**The cart (cargo.md §2).** `Assets/Scripts/SS3D/Systems/Cargo/`:
- `CargoLedger.Cart.cs`: what is in it (`Cart`), taking out (`TryRemove`, `TryClearCart`), shipping (`Ship`: charges each order to its payer while there is room aboard; `CargoDispatch` says what shipped and what nobody could pay for), which orders share a line (`AreAlike`), and what the radio hears (`Announce`).
- `CargoConsole.Cart.cs`: the same from the console. `RequisitionForm.cs` is the printout, `CargoOrderLines.cs` the lines on the screen: the cart and the requests, never what is done with.
- `CargoCoupons.cs`: the coupons in a console and the odds of a new one. `CargoCoupon.cs`: the item, printed by `CigarettePack` ([smoking](../../design/smoking.md) §5).
- `OrderCase.cs`: the locked case a few goodies come in. `SupplyPacker.cs` fills it and `SupplyCrate` and prints their slips.

**The shuttle (cargo.md §6).** `Assets/Scripts/SS3D/Systems/Cargo/Shuttle/`. It is flown by the clock with the emergency shuttle's parts (`EvacShuttle`, `EvacShuttleRoute`, `EvacShuttleBuilder`, `LooseThings`; [evacuation](evacuation.md)), on a hull of its own (`Builds/Game/Data/Templates/Cargo.json`).
- `CargoShuttleSubSystem.cs`, on the hub: `ServerSend` calls it or sends it away, `ServerPlace` and `ServerSecondsToArrival` say where it is, `ServerMessage` is CentCom's message. It buys at the end of the ignition at CentCom and sells on getting back there. The hull is built on the first call and kept, far out in space between trips, until the round or the map changes.
- `CargoShuttleClock.cs`: the timetable, pure: 5.5 s of ignition and 60 s on the way, both ways.
- `CargoDockFinder.cs`: the map's **Cargo Dock** marker, else the nearest airlock Cargo can open with empty space for the hull, out of the emergency shuttle's lane.
- `CargoShuttleLoader.cs`: stands one container a tick on a random free deck tile, a buyer's goodies together, then the mail crate, and puts one letter a tick in it. Creatures step out once it is docked.
- `CargoShuttleFreight.cs`: what is aboard: what may be sold, and who and what CentCom won't take, which goes back inside the airlock on arrival (creatures as it leaves: they can't ride).

**Who pays, and why (cargo.md §3, economy.md §6).** `Assets/Scripts/SS3D/Systems/Cargo/`:
- `CargoLedger.Payments.cs`: `TryBuy` (a private purchase: 1.1 times the price, of which Cargo's budget gets the tenth), the department a request is charged to (`CargoOrder.ChargedTo`, taken when it ships), and what an order costs (`PriceOf`). `CleanWords` takes markup out of everything a player types into an order.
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
- `BountyTerminal.cs` (an `AppTerminal`, [computers](computers.md)), on `StationComputer.prefab`: the mapper's *Bounties: Opens on this app* setting. `BountiesApp.cs`, `BountiesReport.cs` and `UI/Computers/Views/BountiesView.cs`: its app. `BountySheet.cs`: the printout.
- `BountyPad.cs`, `BountyShipment.cs`: what stands on the pad and what of it a bounty wants. `BountyCube.cs`: the reward; `ExportAppraiser` asks it for its price and cuts before the price table.
- The pad and the cube are stand-ins built by `Systems/Cargo/Editor/BountySetup.cs` (`BountySetup.SetupAll`), which also seeds the table once.

**The materials market (cargo.md §7b).** `Assets/Scripts/SS3D/Systems/Cargo/Market/`:
- `MaterialsMarket.cs`: the rules, plain C#: trends, events, news, and what a purchase or sale does to a price. The station's is `ExportMarket.Shared.Materials`, opened by `ExportMarket.Sync` and ticked by `CargoShuttleSubSystem` once the round runs. What is traded, its first price, stock and lowest price are on the rows of `ExportCatalog.asset` (`ExportRow.IsTraded`); `ExportMarket.PriceOf` gives the price the appraiser uses.
- `CargoSheetOrders.cs` (in the folder above; `CargoLedger.Sheets`): the one open order of each buyer (`CargoOrder.Sheets`), settled against the market when it ships (`TrySettle`). `SupplyPack.OfSheets` makes the pack the shuttle loads.
- `MarketTerminal.cs`, another, on `StationComputer.prefab`: the mapper's *Materials market: Opens on this app* setting, and using sheets on it. `MaterialsMarketApp.cs`, `MaterialsMarketReport.cs` and `UI/Computers/Views/MaterialsMarketView.cs`: its app.
- `StockBlock.cs`: the item, which `ExportAppraiser` asks for its price. It and the six new sheets are the steel sheet's model in other colours.

**The jobs.** Cargo Technician and Quartermaster ([gamemodes-roles-traits](gamemodes-roles-traits.md)). The `disposaltest` station has a small bay and a Quartermaster's office to try them in, with a photocopier and a hand labeler ([paper](paper.md)). South of the hall is one open room with Security's, Engineering's, Medical's, Science's and Service's computers. Its floor is five rooms without walls between them, so each department's crates open on its own colour only. A delivery chute in the bay sends a wrapped, tagged crate to the outlet beside its department's computer ([disposal](disposal.md)): Security, Engineering, Medbay, Research and Bar are the tags; the rest comes out at the room's east end.

## Start here

- `Assets/Scripts/SS3D/Systems/Cargo/CargoLedger.cs`: the rules, plain C#. Its lines and the budget behind them are in `CargoBooks.cs`, why it refuses in `CargoRefusal.cs`.
  - Covers orders (Pending → Approved, which is in the cart → Shipped → Delivered; or Denied, Cancelled) and ledger lines. The money is a `DepartmentBudget` handed to `Sync`; the ledger copies the lines the bank posted on it (grant, payroll) in the order the money moved.
  - One `Shared` instance per server, reset when the round id changes.
  - `Tick()` copies the bank's new lines. `Ship` is the shuttle's.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCatalog.cs` and `SupplyPack.cs`: the catalog asset. It holds the packs. `SupplyPack.Picks` packs that many of the contents at random.
- `Assets/Content/Data/Cargo/SupplyCatalog.asset`: the shipped catalog (60 packs, 9 of them goodies, at /tg/'s prices). Balancing data: edit the asset. `SupplyCatalogSetup` only seeds it when it is missing; nothing rebuilds an existing one.
- `Assets/Scripts/SS3D/Systems/Cargo/CargoConsole.cs`, on `CargoOrderingConsole.prefab`: makes that station computer the ordering console ([computers](computers.md)). It holds the catalog and opens the computer on the Supply app.
  - `ServerOrder`, `ServerDecide`, `ServerSetAmount`, `ServerClearCart`, `ServerDenyAll`, `ServerSendShuttle` take the ID card the computer goes by and check its access; an order without Cargo's becomes a request. `ServerAnswer` is what came of the last one.
  - Its server `Update` ticks the ledger, and has the screen sent again when the ledger or the shuttle's `ServerRevision` changes.
  - An order from outside Cargo is announced on the Supply channel (`CommsSubSystem.SendDeviceRadio`), heard on the headsets that carry it ([comms.md](../../design/comms.md) §6).
- `SupplyRequestsApp.cs`: the Supply app's server half, on PDAs and every computer. With a `CargoConsole` on the device it goes through that; elsewhere it requests and buys, and for a head of staff or a cargo technician (`CargoCustomer.HoldsBudget`) orders and decides. `SupplyRequestsReport` is what the screen is sent, and its `Desk` (`SupplyDeskReport`) the cart and requests, for the console and those two; the ledger is the console's.
- `UI/Computers/Views/ShuttleTrack.cs`: the shuttle between its two stops, placed by the seconds left of its flight's whole length (`ShuttleTripSeconds`), so it is where it was when the screen is opened again.
- `UI/Computers/Views/SupplyRequestsView.cs`: the PDA's pages; `SupplyRequestsView.Computer.cs`: the shop on a computer, and `SupplyShipmentColumn.cs` the next shipment beside it. What Cargo adds or takes out shows at once and the server's report then corrects it. `_isPrivate` is the Buy privately switch, in the view only: it picks the prices shown and sends `Buy` instead of `Request`. A view is made anew for each opening and each card, which turns it off. `ShopParts.cs` is shared with Department orders; `ShuttleTrack.cs` is the shuttle's strip.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrate.cs`: the crate. `ServerAdminSetLocked` locks or unlocks a closed secure crate without an ID (the [admin inspector](admin-inspector.md)).
  - A tile object with storage, gated by `IStorageAccessGate` until it's opened. One prefab (`Furniture/Storage/Crates`), the one-tile crate; the large models are exported but not built into a crate yet.
  - Its look is a SyncVar style (`SupplyCrateStyle`, 14 of Eiko's crate models) and a `secure` flag that swaps in the lid with the lock topper. `SupplyCrateLook[]` on the prefab holds each style's meshes.
  - The root keeps the solid box (Default layer) on a kinematic body, with a `Draggable`; the body is drawn by a `Body` child pivoted at its base, with the lid and the contents preview under it, so the crate can squash and stretch.
  - Interactions: Open crate (by hand), Pry open (wooden crates only, crowbar, 1.5 s), Unlock / Lock (secure crates, an ID the lock accepts), Close crate. Closing leaves the lock as it was.
  - `ServerAcceptsId`: the crew record of a private buyer (`CrateShipment.Opener`), or `CheckAccess` against all of `CrateShipment.LockAccess`: the pack's and that of a department that paid. A secure crate with neither (placed from the map editor) takes any ID.
  - Presentation, client only: the lid stretches up and vanishes when opened, while the crate squashes, stretches after it and springs back; closing drops the lid back on and both squash before settling (DOTween on the `Body` and lid pivots). The topper's lights are red lit while locked and green lit once unlocked. An open crate that holds something shows Eiko's packing chips (a `Packing` child of `Body`) with scaled-down copies of up to three different items nestled in them (`SupplyCrateContentsPreview`, from `ItemMeshCopy`); an empty one shows neither.
  - Examine (`ExamineCargoKeys`): `Describe` (an `IExamineDescriptionProvider`) names the style in the description; `AppendSections` adds the label (pack name, and orderer or buyer if any) and the lock or lid state. Never the contents or the order number.
  - **Packing slip:** `ServerPack` also tapes a sheet of paper (`_packingSlip`, the Paper item) to the outside of the crate (`_slipMount`, a [paper](paper.md) `PaperMount` on the body's front face, moved to fit each style), printed by the server with `PackingSlip.Build` ([paper](paper.md)): order number, pack, cost, orderer, approver, station (`StationNames`), shift time, a checklist of the contents, a notes area and a box to stamp. `PackingSlipAudit.Roll` decides what is wrong with it (`ManifestError`, flags): another station, things left off it, or things never packed (`SupplyPacker`). What doesn't fit the crate goes in the toolboxes and medkits in it, then beside it. The contents preview and the packing chips ignore the slip (`SupplyCrateContentsPreview.GoodsCount`): it's paperwork, not goods.
- `Assets/Scripts/SS3D/Systems/Cargo/PackingSlipAudit.cs`: the grading rules, plain C#. Only approval stamps (APPROVED, or the generic RECEIVED) and DENIED count; any number of the right one is a good job, one of the wrong one a bad job, neither is "stamp it first". `Roll` is which mistakes a slip gets, each at `ErrorChance`. The rates are /tg/'s: 12% of the cost for a correct slip approved (at most 120), the cost and 24% for a wrong one denied, 48% off for a bad job (at most 480). An unstamped slip pays nothing.
- `Assets/Scripts/SS3D/Systems/Cargo/PackingSlipReceipts.cs`: the server's record of each slip (order, cost, mistakes). Stamping changes nothing by itself.
- **Getting the slip:** click the crate with an empty hand to tear the slip off (`PaperMounts`, above opening the crate), closed or locked. With the slip in hand a click opens the crate; sticking it back on is in the radial menu. What is in a locked crate is always as the slip says; only the station's name on it can be wrong.
- **Sending it back:** put the slip aboard, loose or in something. `ExportSale` grades every slip it finds and posts the result (`CargoLedger.PostPaperwork`: the order becomes Received, or Disputed if it was denied), and CentCom's message says how it went. The ledger line names no one: a stamp can be stolen, and the paperwork can't tell. An order's paperwork settles once. A penalty takes what's left of the budget and never more, so the budget doesn't go below zero (an order it can't cover doesn't ship). Who stamped a slip is kept on the server only (`NetworkedCanvas.ServerTryGetStamper`); admins can read every change to it with `paperlog` ([paper](paper.md)).
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrateStyle.cs`: the styles and their rules (`AlwaysSecure` for Personal, Plasma, Security and Weapons, whose lids carry the lock; `NeedsCrowbar` for Wooden, which never takes a lock).
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrateSpawner.cs`: stands a crate on a tile of any map, one to a tile and never on a player (`IsFree`, `ServerStand`). A pack's furniture (an emitter, the janitorial cart) is not spawned until the lid comes off: `SupplyCrate.Furniture` keeps it, `ServerOpen` stands it on free tiles around the crate with its bolts undone (`ServerStandBeside`), and `ExportAppraiser` prices it while it is still packed.
- **Selling**, all in `Assets/Scripts/SS3D/Systems/Cargo/`:
  - `ExportCatalog.cs` and `Assets/Content/Data/Cargo/ExportCatalog.asset`: the price table. A row has a price, how it counts (`ExportMeasure`: each, by the piece, by whole sheets of a material, a tank's fill, food, crates), how much each sale takes off and how long it takes to recover. The first row that pays for a thing buys it. `ExportCatalogSetup` only seeds it when it is missing.
  - `ExportMarket.cs`: how far each price has fallen this round, worked out from the round clock when asked, and the materials market. `Copy()` is for quotes.
  - `ExportAppraiser.cs`: what a thing and everything in it sells for (an `ExportReport`), used by both the sale and the scanner, so they agree.
  - `ExportSale.cs`: sells a list of goods, grades the slips among them, pays the barcodes and removes everything. `MaySend` says what may never leave.
  - `UniversalScanner.cs`: the hand tool, an `IAimedTool` and `IAimMarker` like the light replacer. Aimed, its scan outranks every other click; carried, it comes last. Its raised hold is the security pistol's, moved onto its handle, in `HeldItemPoses.asset`. Its barcode is `ISaleTagged` ([disposal](disposal.md)) on `Parcel` and `FurnitureParcel`; the cut goes to the account through `EconomySubSystem.ServerCredit` ([economy](economy.md)).
- Recipes: `Assets/Scripts/SS3D/Systems/Cargo/Editor/CargoContentPrefabRecipes.cs` (**SS3D → Cargo → Run Content Prefab Recipes**, batch `RunAllBatch`). It builds the catalog, export prices, crate, bounty pad, universal scanner and console prefabs, and their Items database and map-editor registration (the crate and the pad are tile objects). Crate art comes from `Tools/export_cargo.py` (Eiko's `crates.blend`, to go to SS3D-Art): every style's body, lid and secure lid in both sizes (only the small ones are used), and the packing chips. The console is Eiko's retro Cargo Computer (`ClassicComputers.fbx`, exported from `ClassicComputers.blend` by `Tools/export_classic_computers.py`). Its screen plays `Art/Videos/Consoles/ConsoleSupply.webm` through [furniture](furniture.md)'s `MachineScreenVideo`.

## Loans to CentCom

[cargo.md](../../design/cargo.md) §6b, in `Assets/Scripts/SS3D/Systems/Cargo/Loan/`:
- `ShuttleLoan.cs`: when CentCom asks and what, plain C#. `CargoShuttleSubSystem.ServerLoan` is the round's, ticked by the round clock. `loan now` (`LoanCommand`) is its `Hurry`.
- `ShuttleLoanOffer.cs`: the reasons, with their words and pay. To add one: a `ShuttleLoanKind`, a line in `All`, and its cargo in `ShuttleLoanCargo.Of`.
- `ShuttleLoanCargo.cs`: what comes, as actions that `CargoShuttleLoader` gives a free deck tile each, one a tick. Its crates have no packing slip (`CrateShipment.HasSlip`), and the bomb is armed by `SyndicateBomb.ServerSetTicking`.
- `CentComPaperwork.cs`: the documents, the stamp flag each needs, and settling them when the shuttle sells. A photocopy isn't one, and sells as paper does.
- `CargoShuttleSubSystem.ServerLend`, from `CargoConsole.ServerLendShuttle`, starts the trip (`CargoShuttleClock.Lend`: no ignition, five minutes). `CargoLedger.PostCentCom` books the money. `ShuttleLoanStrip.cs` draws the offer on the console.
- `ShuttleLoanTests` (EditMode): the times, the trip, and that every stamp and crate exists.

## Mail

[cargo.md](../../design/cargo.md) §6a, in `Assets/Scripts/SS3D/Systems/Cargo/Mail/`:
- `MailRoom.cs`: how much is waiting and how much was opened, plain C#. `CargoShuttleSubSystem.ServerMail` is the round's, ticked by the round clock; `CargoShuttleSubSystem` puts its `Summary` in the outcome on `RoundOutcomeBuilt`. `mail now` (`MailCommand`) is its `Hurry`.
- `MailPost.cs` writes one piece for the crate (`SupplyCrate.ServerMakeMailCrate`); `MailAddressee.Living` is who may get one.
- `MailPiece.cs`, on `MailLetter.prefab` and `MailEnvelope.prefab`: the name, the colour and who may open it, by `Mind`. It is an `IDisposalDelivery`, so the tagger and the sorting pipes treat it as a parcel ([disposal](disposal.md)).
- `MailGoodies.cs`: /tg/'s weighted lists, in code. Add a line when the game gets another of its things. `JunkMail.cs`: the junk.
- `SpaceCash.cs`: a bill and paying it into an account.
- The meshes and paper materials in `Assets/Art/Models/Items/Functional/Generic/Mail/` are baked from SS3D-Art's folder and space cash and the small parcel. The paper's colour is the material's tint on the palette's white cell.

## Extension points

- **New packs or prices:** edit `SupplyCatalog.asset`. Every pack's contents must be real items (`SupplyCatalog.Validate`, checked in `CargoScenarios`). Each pack picks its crate style and whether it ships secure.
- **A pack a department may have free:** set its *Department* in the catalog asset.
- **A pack whose toolboxes come filled:** tick *Fills Boxes* and list each toolbox with its contents right after it.
- **A new item that is spawned by id** needs to be in `Databases/Items.asset` as well as the Addressables group, or it spawns as nothing ("Container does not found!").
- **A pack that brings a machine:** list its asset reference in the contents like an item. It needs a `Draggable`, or nobody can move it from where it came out.
- **A pack that brings a creature:** put its NPC prefab in the pack's *Creature* (`SupplyPack.Creature`). Such a pack may have no items. `SupplyCrate` has `SupplyCrateSpawner.ServerSpawnBeside` set it down next to the crate, and the manifest counts it. The MULEbot crate is the one example ([bots](bots.md)).
- **A new bounty:** add a row to `BountyCatalog.asset` (`BountyCatalog.Validate`). Its goods must be items, or furniture that can be dragged: nothing else gets onto the pad. Tick *Found only* when nobody can make or buy them.
- **A new export:** add a row to `ExportCatalog.asset`. A thing may be in only one row (`ExportCatalog.Validate`). Then check no pack turns a profit (`ExportTests`).
- **A new crate style:** add the model to the blend, the name to `STYLES` in `export_cargo.py` and to `SupplyCrateStyle`, then rerun the export and the recipes.
- **Another cargo shuttle layout:** edit the official template `Cargo.json`, with the emergency shuttle's rules ([evacuation](evacuation.md)). Its `Floor` cells are where crates may stand, one each. `CargoShuttleTests` says what is missing.
- **Where it docks:** place the **Cargo Dock** marker (Scripts → Spawn Points, `SpawnPointKind.CargoDock`) in the bay's airlock, pointing out to space. The ghost shows the whole hull, red where something is in the way, and Validate Map checks the same tiles (`DockSpace`): a marked dock is used as it is, and docking removes what is built there. The shipped maps have none and use the nearest airlock.
- **Testing it:** `CargoShuttleSubSystem.ServerHurry` cuts short what it is doing (`CargoShuttleTrip` in the PlayMode tests).

## Pitfalls

- **The crate is on `FurnitureTop`, not `FurnitureBase`.** It may stand on something flat there, such as a bounty pad or an old cargo pad. `FurnitureStacking` still keeps the crate out of solid furniture on the other layer, and `NpcFootprints` blocks creatures with it from where it stands. It is `indestructible`: a damageable one would need to spill its contents (`LockerSpill`).
- **A tile object stays registered where it was placed until something moves it.** `DragTileFollower` registers the crate where it is let go or stops sliding (`Draggable.ServerCameToRest`), which frees its tile and keeps a saved map right. If that tile is taken it stays registered on the old one.
- **Maps saved before schema 5 list crates as items.** `ItemToFurnitureMigration` places each on its tile, or the nearest free one, with its contents.
- **A pack may never sell back for more than it costs.** `ExportTests.NoPack_SellsBackForMoreThanItCosts` counts the contents, what they come filled with, the crate and the slip's reward. Raise the pack's price in the asset and in `SupplyCatalogSetup`.
- **Run All strips parts from shipped prefabs.** It rebuilds the crate, bounty pad, console and trash room prefabs without what later passes added (teardown, damage, stock parts). Run the one setup you changed (`BountyPadSetup`, say), or restore the others from git.
- **The cargo pad is only a floor plate now.** The shuttle replaced it, but `Firststation` and `RuntimeStation` have some laid, so the tile object stays and a map still loads. Nothing reads it.
- **Grading needs the slip's own record.** `PackingSlipReceipts` lives on the server for the round; a slip without one is scrap paper.
- **The hull is out in space between trips, not gone.** Whatever is left aboard, bolted down or not loose, comes back with it.
- **Crates dragged off the shuttle stay registered on its map until they are let go on the station** (`DragTileFollower`).
- **The ledger keeps the first catalog it saw for a round.** To swap catalogs in a test, call `CargoLedger.Shared.Sync(<other round>, null, null)` first (`CargoScenarios` does).
- **The budget starts a shift at 0** and receives its first grant after the round-start spawns. A test that orders sets the budget first (`CargoScenarios.FundCargo`).
- **Shape keys in SS3D-Art parts:** a mesh with shape keys imports into Unity as a `SkinnedMeshRenderer`, and `ImportedItemPrefab.BakeMesh` then finds no `MeshFilter` ("Sequence contains no matching element"). Blender also ignores vertex positions written under shape keys. Both export scripts clear them before baking.
- **Secure lids in the blend are modelled beside their crates.** The export centres each one on its lid; the Unity recipe then rebases every lid on its base centre, so the pop and squash scale from where the lid sits.
- **The contents preview copies an item's renderers, so it must skip auxiliary ones.** It leaves out any renderer with `SelectionRenderingLayers.ExcludeFromSelectionPick`. The hover outline adds no renderers to an item ([interactions-runtime](interactions-runtime.md)).
- **`SupplyCrate` must not name anything `Owner`:** `NetworkBehaviour.Owner` is FishNet's connection owner. The orderer is `OrdererRecord`.
- **Folder cycles:** Cargo must not reference StructuralDamage (it already depends on Furniture and others), nor anything that depends on Cargo. `SystemsFolderCycleTests` ratchets the pair count.

## Tests

- EditMode:
  - `CargoLedgerTests`: ordering, requests, a head of staff paying from their department, private purchases, approval and denial, what opens a locked crate, mistakes on slips, overspending, the bank's lines, round reset, manifest text.
  - `ComputerAppTests.ADepartmentsOrders_ArriveWhole`: the department orders app's bytes. Its rules are in `CargoLedgerTests`.
  - `BountyTests`: the shipped table, offers and waits, patrols, the station's list, the app's bytes.
  - `CargoConsoleTests`: the Supply app's bytes, and which orders share a line.
  - `CargoShuttleTests`: the timetable, the shipped hull, and that each shipped station has an airlock it fits at.
  - `ExportTests`: falling and recovering prices, boosted goods, quotes, ledger lines and cuts, the shipped price table, and no pack sold back at a profit.
  - `MailTests`: when mail comes in and how much, what each job may get, a paper colour for every department.
  - `CargoJobsTests`: the two jobs' slots, pay, access and clothes.
- PlayMode `CargoBayScenarios`: a Cargo Technician starts in `disposaltest`'s powered bay, and their ID opens it, not the office, and gets a crate by the shuttle at the bay's dock. Engineering's computer takes a free order by its card only, and the crate opens in Engineering, where it pays Cargo. A wrapped crate down the bay's chute comes out at each department it is tagged for in turn.
- PlayMode `CargoShuttleScenarios`: it brings the cart's crate, won't leave with somebody aboard, brings back whoever steps on later, and sells a crate with goods and a barcoded parcel as the scanner quoted, the mop nobody buys being gone too; then it comes again.
- PlayMode `CargoScenarios`:
  - order → paid as it ships → crate in its pack's style → manifest → opens by hand → shows its contents → closes;
  - a crate stops a walking body; dragged off its tile it leaves the tile free; an old item entry loads as furniture;
  - a crate is never stood on somebody; a body that starts inside a crate walks out;
  - a wooden crate refuses a bare hand and pries open with a crowbar;
  - emitters stay locked in their crate and come out around it unbolted; fifty planks are one stack;
  - a secure crate refuses no ID and that of whoever ordered it, unlocks for an ID with the pack's access (green light) and locks again; one bought privately opens for its buyer only;
  - the console takes an order and an approval without any card, and a head of staff is known by theirs;
  - the crate carries a printed packing slip for its order; stamped APPROVED and sold, it earns its reward on the ledger, naming no one.

## Depends on / Used by

- **Depends on:** [economy](economy.md) (the budget), [machine-interface](machine-interface.md), [id-access](id-access.md), [inventory](inventory.md), [examine](examine.md), [chat-audio-screens](chat-audio-screens.md) (Supply radio), construction (`ConstructionTool` crowbar check), [electricity](electricity.md) (console power).
- **Uses:** [paper](paper.md) for the packing slip (`PackingSlip`, `NetworkedCanvas.ServerPrint`, `NetworkedCanvas.ServerFlagSet`).
- **Uses for selling:** [disposal](disposal.md) (parcels), [atmospherics](atmospherics.md) (canisters), [substances](substances.md) (tanks).
- **Uses for the shuttle:** [evacuation](evacuation.md) (the flight), [shuttles](shuttles.md), [tile](tile.md) (the dock marker).
- **Used by:** [bots](bots.md) (the MULEbot comes with its crate).

## Related docs

- Design (read-only): [cargo.md](../../design/cargo.md)
- Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md)
- Milestone: [crew-life.md](../../milestones/crew-life.md) L4
