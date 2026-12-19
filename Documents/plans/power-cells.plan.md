---
name: Power cells
overview: Make the power cell a real battery. The APC holds one in a slot behind a crowbar-pried cover, and a cell charger on the Equipment channel refills one. No cell means a dead APC.
todos:
  - id: charge-store
    content: "blind: IChargeStore (kWh only) with IPowerStorage extending it, PowerCellItem (finite and Infinite cells, SyncVar<byte> percent rounded up while above zero), EditMode cell math"
    status: completed
  - id: apc-facade
    content: "blind: ApcController delegates to the slotted cell, Channels None when empty, ApcBatteryState.Missing, CellPresent snapshot field, registration waits for the starting cell, teardown guard, EditMode"
    status: completed
  - id: grid-recharge
    content: "blind: IGridOnlyConsumer in PowerAreaConsumers, pass-2 APC refill from producer surplus in UpdateAreaScopedPower, EditMode (ApcCellRechargeTests, AreaApcPowerDistributionTests)"
    status: completed
  - id: cover-and-slot
    content: "blind: ApcCover, pry/close/take/insert interactions, broken APC forces the cover open, examine text, the pure gate function, EditMode"
    status: completed
  - id: charger
    content: "blind: PowerCellCharger as a grid-only MachinePowerConsumer with its slot, refusals, idle/in-use edges, examine, EditMode (last commit, droppable)"
    status: completed
  - id: docs
    content: "blind: ENG17 catalog row, plan link in the ENG slice, engineering-tools PR 4 split, art wishlist and roadmap regenerated; after the build, electricity system map and ENG17 status (update-system-docs)"
    status: completed
  - id: prefab-recipes
    content: "rig: tier-B recipes for APC (slot, starting cell, cover), PowerCell and PowerCellAdmin, PowerCellCharger; NetworkObject behaviour rebuild; ObjectSetupAuditTests, WallMountColliderTests, item size table"
    status: completed
  - id: playmode-scenarios
    content: "rig: PlayMode swap loop, charger fills a drained cell, broken and blown-off APC, Staggered refusal, PowerLossScenarios assertions"
    status: completed
  - id: mppm-checks
    content: "rig: MPPM remote client sees cover, contents, examine and the panel's No-cell state; clean remote log across a wall blast and a Map Editor erase with a cell inside"
    status: pending
  - id: panel-visual
    content: "rig: validate.sh visual capture of the APC panel's battery bar with no cell, then the owner's look"
    status: pending
  - id: map-edits
    content: "rig: in the Map Editor add a charger and one spare cell to classic-ministation's Engineering, save (it is on the dual-grid walls itself since 2026-12-13; no copy to re-run)"
    status: pending
isProject: false
---

# Power cells

Today a power cell is a prop. `PowerCell.prefab` has no charge, `PowerCellCharger.prefab` has no slot or charging code, and the APC keeps its battery inside `ApcController` (5 kWh, 10 kW, a SyncVar that fills at spawn and never refills from the grid). This plan makes the cell an item that holds charge, gives the APC a slot for it behind a crowbar-pried cover, and makes the charger work.

Branch: build it on its own branch from `develop`. The checkout this plan was written on is `feature/survival-box-medipen` (PR 1721), which must not carry this work.

## Implements

- **Slice:** ENG, Station Engineer, MVP2b. A new catalog row **ENG17** in [expected-content-station.md](../milestones/expected-content-station.md), tier `expected`, beside ENG6 (replacing a broken APC's frame or electronics, which this plan does not touch). Linked from the ENG row of [mvp2-full-shift.md](../milestones/mvp2-full-shift.md).
- **Design:** [electricity.md](../design/electricity.md) §4 (the APC's own cell, its panel), §5 row 4 (recharging), §6 (repair), §7 (hazards), §11 (handheld cells stay out); [engineering-tools.plan.md](engineering-tools.plan.md) PR 4, whose cover and cell swap this plan takes over.
- **Deviates from electricity.md §4** ("a real panel that opens (screwdriver) to expose its breaker and cell"): the cell sits behind a crowbar-pried cover and the wire panel stays behind a screwdriver, as in /tg/ (`code/modules/power/apc/apc_tool_act.dm` `crowbar_act`, `screwdriver_act`). /tg/ backs it, so it is a revision under Design changes, not a blocking question.
- **Out of scope:** handheld cells for the baton, taser or other tools (electricity.md §11); ENG6 frame and electronics replacement; the APC wire set and breaker reset (engineering-tools PR 4); the cover-open APC model; cell tiers.

## Starting state

- [PowerCell.prefab](../../Assets/Content/WorldObjects/Items/Functional/Parts/PowerCells/PowerCell.prefab): `Item` only, `_weight 0.7`, size class 1, `_startingTraits` empty. `PowerCellAdmin` is a variant. The `Powercell` trait asset exists and nothing uses it.
- [PowerCellCharger.prefab](../../Assets/Content/WorldObjects/Furniture/Machines/Engineering/PowerCellCharger.prefab): no slot, no consumer, no charging. Placed twice in `Firststation` (`Firststation-dualgrid` until 2026-12-13), once in `Tilemaps/teststation`, never in `classic-ministation`.
- [ApcController](../../Assets/Scripts/SS3D/UI/MachineInterface/ApcController.cs) implements `IPowerStorage` itself with serialized `_maxCapacityKwh 5`, `_maxDischargeRateKw 10`, `_maxChargeRateKw 10`, and a SyncVar `_storedEnergyKwh` set to full in `OnStartServer`. The cell never refills: `UpdateAreaScopedPower` passes `min(demand, available)` as grid supply, so `PowerAreaConsumers` never sees a surplus, and `Circuit` skips APC cells when it charges storages.
- `PowerStorageMath` is already "shared for APC cells, SMES, and batteries". `IPowerStorage : IElectricDevice` needs a `PlacedTileObject`, so a handheld cell cannot implement it as it stands.
- A wall-mounted APC leaves its wall by the tile-clear cascade (`BuildChecker.GetToBeClearedLocations`, then `TileMap.ClearLocations`), not by `StructuralDamageService.RemoveDestroyed`. A broken APC (`BreakableDevice`) stays on its wall.
- No tool kind exists yet (engineering-tools PR 2). `ConstructionTool.Is(item, ConstructionToolKind.Crowbar)` does.

## Owner questions

None of these blocks the build. The build follows the recommendation until the owner says otherwise. No deviation from a design doc lacks /tg/ backing, and no milestone gate or dependency list changes.

1. **Cell numbers and charger rate.** One cell kind sized as today's APC cell: 5 kWh, 10 kW out, 10 kW in; the charger fills at the cell's 10 kW, so empty to full takes 30 minutes. electricity.md §11 leaves the numbers to a balancing pass. **Recommend:** keep them. Touches `charge-store`, `charger`.
2. **Cover lock.** /tg/ locks the cover by default and a user with access toggles it from the APC's interface (`apc_main.dm:65`, `apc_tool_act.dm:252`, `apc_main.dm:494`). electricity.md §4 says "physical possession is the gate". **Recommend:** no lock, anyone with a crowbar can pry it; a lock can be added later behind the APC's access gate. Touches `cover-and-slot`.
3. **Pry time.** /tg/ opens the cover instantly (only a broken cover takes 5 s). **Recommend:** a 2 s interruptible pry (moving, being hurt or knocked down cancels it) so sabotage has a visible window; close, take and insert stay instant. Touches `cover-and-slot`.
4. **Surplus priority.** Leftover producer surplus goes to APC cells first, then to SMES recharge. /tg/ states no order. **Recommend:** APC cells first, because a dark room is the failure players see. Touches `grid-recharge`.
5. **Short-surplus split.** First-come in the circuit's APC list order, not equal or proportional. **Recommend:** first-come, because a short surplus only happens when loads already take everything first. Touches `grid-recharge`.
6. **Cut the charger.** It is the last commit and can be dropped before the PR opens. A drained cell is rare in a round (a long outage, or a pulled cell). **Recommend:** keep it, because you asked for it. Touches `charger`, `map-edits`.
7. **Charger accepts the APC's cell.** /tg/'s charger takes only `/cell` and its APCs hold `/battery`, so the same item could not do both. We have one cell kind. **Recommend:** one kind, which makes "pull the drained cell, charge it, put it back" a real flow. Touches `charger`, `charge-store`.
8. **Default map.** Add the charger and one spare cell to classic-ministation's Engineering room, on that room's APC. /tg/ keeps spare cells in Engineering and Tech Storage. **Recommend:** yes, in the same Map Editor edit. Touches `map-edits`.
9. **Dual-grid copy.** `classic-ministation-dualgrid` is made from `classic-ministation` by the editor menu SS3D > Map Import > Copy Map With Dual-Grid Walls. Both templates changed together in c584c10a3, so I could not tell whether the copy holds edits of its own. **Recommend:** edit classic-ministation, re-run the copy with Replace, and edit by hand only if you know of dual-grid-only edits. Touches `map-edits`. **Update 2026-12-13:** moot. classic-ministation is now the dual-grid map itself and both `-dualgrid` copies are gone; edit `classic-ministation` and `Firststation` directly.
10. **ENG17 tier.** A new row in the Station Engineer slice, tier `expected` like ENG6 and ENG16. **Recommend:** `expected`; raise it to `must` only if you want the swap in the MVP2 slice. Touches `docs`.
11. **Cover-open model.** The cover state shows in the examine text and the panel, with no model change, so ENG17 lists no `none:` art item and the art wishlist is unchanged. **Recommend:** defer; add `none: APC with its cover open` to the row if you want the model on the wishlist. Touches `docs`.

## Design changes

- **electricity.md §4, panel paragraph** (revised): the APC has a cover that opens with a crowbar and a wire panel behind a screwdriver; only one is open at a time; a broken APC's cover is knocked off and cannot be locked. Source: `apc_tool_act.dm:236-265` (`crowbar_act` refuses while `panel_open`), `apc_main.dm:374-378` (`atom_break`).
- **electricity.md §4, "Own internal cell"** (revised): the cell is a removable power cell item in the APC's slot, and with no cell the APC powers nothing. A broken APC keeps its cell for anyone to take; an APC that leaves its wall takes the cell with it. Source: `apc_main.dm:243-254` (`Destroy` runs `QDEL_NULL(cell)`), `apc_main.dm:312-314` (no cell forces channels off).
- **electricity.md §4, new "Cell charger" paragraph:** a charger on the Equipment channel refills the cell in its slot from grid power only, never from the APC's own cell, and it takes any power cell. Its slot is open to take from even when the charger is unpowered. Source: `code/game/machinery/cell_charger.dm` (`charge_cell(..., grid_only = TRUE)` at :146, `power_channel = AREA_USAGE_EQUIP` at :6, removal with no power check at :104-109). Departure from /tg/: one cell kind, so the charger takes the APC's cell.
- **electricity.md §5, "Recharging" row** (unchanged text, now built): the APC refills its cell from producer surplus, not from SMES output, so an outage's SMES power serves loads.
- **electricity.md §11:** the handheld-cells bullet gains "the cell item now exists for the APC and charger; use in tools and weapons stays out".

## Decision log

| # | Decision | Tag | Source |
|---|---|---|---|
| 1 | The cell is an item; the APC delegates its storage to the slotted cell; no cell, no power | tg | `apc_main.dm:312-314`; electricity.md §4 |
| 2 | Spawn charge is 100%, as the APC does today | adaptation | /tg/ `start_charge = 90` (`apc_main.dm:41`); full keeps today's rounds unchanged |
| 3 | One `PowerCell` kind: 5 kWh, 10 kW out, 10 kW in (the values `ApcController` serializes today) | taste | OQ 1; electricity.md §11; SS14 `Prototypes/Entities/Objects/Power/powercells.yml` has four tiers |
| 4 | `PowerCellAdmin` is infinite: a finite 1000 kWh plus an Infinite flag inside `PowerCellItem`, so no reader sees infinity or NaN | adaptation | readers divide and clamp (`ApcStatusDeriver`, `BuildApcStats`) |
| 5 | `IChargeStore` is a kWh-only interface; `IPowerStorage` extends it; `PowerCellItem` is a NetworkBehaviour, not an `IElectricDevice` | adaptation | `IPowerStorage : IElectricDevice` needs a `PlacedTileObject` |
| 6 | `PowerStorageMath` is reused unchanged | SS3D | its own doc comment: "shared for APC cells, SMES, and batteries" |
| 7 | `ApcController` is a facade over the slotted cell (zero capacity when empty); its `_storedEnergyKwh` SyncVar and serialized capacity and rate fields are removed | adaptation | electricity.md §4 |
| 8 | The APC refills its cell from grid surplus, in a second pass after all loads | SS3D | electricity.md §4, §5 row 4; /tg/ `charge_channel` `apc_main.dm:694` (cap `min(cell.chargerate, maxcharge * CHARGELEVEL)`, `CHARGELEVEL` at :9, 180 kW at 5 kWh so it never binds) |
| 9 | The refill draws producer surplus only, never SMES output | adaptation | electricity.md §3; /tg/ counts SMES in its surplus |
| 10 | APC cells before SMES recharge on leftover surplus | low-confidence | OQ 4 |
| 11 | First-come split in APC list order; per-cell cap `min(10 kW, headroom / tick, surplus left)`; the draw is subtracted before `ChargePendingProducerSurplus` | taste | OQ 5; tick order `HandleCircuitsUpdate` |
| 12 | Grid-only is a marker interface `IGridOnlyConsumer { ServerOnFunded(kw, tickSeconds) }`, not an `IPowerConsumer` member | tg | `cell_charger.dm:146` `grid_only = TRUE` |
| 13 | In `PowerAreaConsumers`, regular consumers allocate from grid + cell as today; grid-only consumers allocate from `max(0, gridSupply - regularPoweredDemand)` and never cause a cell draw; `cellDrawKw` counts regular consumers only; the cell-refill branch becomes `max(0, leftover - gridOnlyPowered)` | adaptation | `AreaApcPowerDistribution.PowerAreaConsumers` today |
| 14 | `demandKw` and `gridDrawKw` in `UpdateAreaScopedPower` keep their meaning and include the charger, so the grid books its draw; the panel's `GridMeetsLoad`, `BatteryDraining` and "External power available" count regular loads only | taste | keeps the panel's meaning |
| 15 | Shed order: regular consumers are funded first, so the charger sheds first in its channel by construction | adaptation | `PowerConsumerAllocation` is all-or-nothing per consumer |
| 16 | The cover is a sibling `ApcCover` with its own SyncVar<bool> | adaptation | the APC's breaker and channels already own their state |
| 17 | The crowbar pries the cover (`ConstructionTool.Is(..., Crowbar)`); closing, taking and inserting are instant | tg | `apc_tool_act.dm:236-265`, `apc_attack.dm` `attack_hand` |
| 18 | The pry is a 2 s `DelayedInteraction` cancelled by moving, a hit or a knockdown | taste | OQ 3; precedents `WallPanels`, `AirLockWeldInteraction`; `DelayedCancelReason` |
| 19 | No cover lock | SS3D | OQ 2; electricity.md §4 "physical possession is the gate" |
| 20 | Take: empty hand, cover open. Insert: cover open, slot empty, the item is a `PowerCellItem`, APC not broken | tg | `apc_tool_act.dm:55` `cell_act` |
| 21 | A broken APC's cover is forced open (server write only) and "Take cell" is offered | tg | `apc_main.dm:374-378` |
| 22 | An APC or charger that leaves its wall or floor deletes its cell; a broken one keeps it | tg | `apc_main.dm:243-254`; `cell_charger.dm:91-92` |
| 23 | No `StructuralDamageService` change: the wall-mount cascade is `BuildChecker.GetToBeClearedLocations` and `TileMap.ClearLocations`; `AttachedContainer.OnDestroyed` purges the cell | SS3D | code read, `PowerLossScenarios.BlownWall_TakesTheApc` waits for `apc == null` |
| 24 | The container-change handler returns unless `IsServerInitialized` and a `_tornDown` flag is clear, and reads the cell from `container.Items`, never `Item.Container` | adaptation | electricity.md Pitfalls ("Deleted APC kept powering its room"); inventory map pitfall on client container events |
| 25 | The APC packs its starting cell (`_startingCell`, spawned into the slot by `ApcController.PackStartingCell`) before it registers with the electricity and area systems, so a cell-less APC never writes Inactive at spawn | adaptation | electricity.md Pitfalls ("Never assign Inactive then Powered") |
| 26 | The slot is an `AttachedContainer` 1x1, `_hideItems` true, `_attachItems` true, `_hasUi` false, `_hasCustomInteraction` false (the cover owns the interactions), no Filter, `_saveContents` off. "Is a power cell" is the `PowerCellItem` component, checked by the interactions | adaptation | survival box precedent; a trait Filter would need the `Powercell` trait on the prefab, and the component check cannot drift from it |
| 27 | The charger is `PowerCellCharger : MachinePowerConsumer, IGridOnlyConsumer` on the Equipment channel | tg | `cell_charger.dm:6` |
| 28 | The charger accepts the APC's cell | adaptation | OQ 7; /tg/ `cell_charger.dm` takes only `/cell` |
| 29 | Charger rate = the cell's `MaxChargeRateKw` (10 kW) | taste | OQ 1; /tg/ uses a quarter of the cell rate (`cell_charger.dm:10`) |
| 30 | Charger idle 0.01 kW, in use 10 kW; `isIdle` is written server-side in three places only: cell inserted (idle if full), cell removed (idle), cell full (idle, from `ServerOnFunded`) | taste | `Boombox.cs:110` precedent; electricity system map Pitfalls ("Never assign Inactive then Powered in the same tick") |
| 31 | Charging is booked inside the same `PowerAreaConsumers` pass through `ServerOnFunded`; there is no `OnTick` handler | adaptation | electricity.md Pitfalls ("OnTick runs on every peer") |
| 32 | Charger refusals adopted: broken, slot occupied, Equipment channel off (the charger blinks red). Dropped: open panel, unanchored | adaptation | `cell_charger.dm:52-71`; the charger has no `MaintenancePanel` and nothing is anchored until engineering-tools PR 5 |
| 33 | Removal from the charger is always allowed; a cell stays put when the channel drops and charging stops | tg | `cell_charger.dm:104-109`, `:138` |
| 34 | A full cell, including the Admin cell, is accepted and ignored by the charger | tg | `cell_charger.dm:138` returns at 100% |
| 35 | Replication: cover SyncVar; slot contents by the container's SyncList; cell charge as a server float plus a `SyncVar<byte>` percent written on change; examine reads the byte; derivers, the snapshot and the server's loop check read the float | adaptation | clients cannot read the server float |
| 36 | The byte rounds up while the float is above zero, so the client's hum and the server's agree | taste | |
| 37 | The APC's ambient loop runs when the APC is unbroken, a cell is present and its percent is above 0 | adaptation | `ApcController.IsLoopRunning` is read on clients |
| 38 | Panel: `ApcBatteryState.Missing`, "No power cell installed.", an empty battery bar, `CellPresent` in the snapshot; no new UXML region | adaptation | `ApcInterfaceSnapshotSerializer` is hand-written, so this is a wire change |
| 39 | Examine: "The cover is open or closed and the power cell is installed or missing"; the charger shows "Current charge: N%" | tg | `apc_main.dm:355`; `cell_charger.dm:30-32` |
| 40 | The four interactions go through the generic pipeline (`CmdRunInteraction`, `TryValidateGameplayGates`, `Hand.CanExecuteInteraction`) and call `hand.CanActNow()` in `CanInteract` | SS3D | `InteractionController.cs:907,1315`; `Hand.cs:65,190,283`; a dead actor's `HealthSnapshot.CanUseArms` is false (`HealthSimulation.cs:443,470`) |
| 41 | Cell charge and slot contents are not persisted; `PersistenceEnvelope.CurrentSchemaVersion` does not bump | SS3D | 2026-11_object-setup-persistence.md Q2 |
| 42 | `Protocol-Bump: yes` on each commit that adds a NetworkBehaviour, SyncVar or snapshot field; `Version-Bump: minor` on the cover-and-slot commit and the charger commit | SS3D | AGENTS.md versioning |
| 43 | Phases are commits on one branch, not PRs; the branch is not playable until the rig batch wires the prefabs | SS3D | AGENTS.md "one delivery per branch" |
| 44 | No authored cell-less APC; palette-placed and Dropper-copied APCs are packed on spawn | adaptation | `ApcController.PackStartingCell` runs in `OnStartServer` whenever the slot is empty |
| 45 | Map edits only through the Map Editor; never run the importer and never hand-edit the JSON; `Firststation` is untouched (its 2 chargers start working). Until 2026-12-13 this also named the Copy Map With Dual-Grid Walls menu and `Firststation-dualgrid`; both shipped maps are now dual-grid themselves | SS3D | `Tools/map_import/classic_ministation.py` docstring: the template "is the source of truth now, edited in the in-game map editor" |
| 46 | Charger and one spare cell in classic-ministation's Engineering | taste | OQ 8 |
| 47 | Excluded /tg/ behaviours: rigging, corruption and explosion, EMP, shorting, ethereal drain, `fork_outlet_act`; swapping a cell does not shock | taste | scope |
| 48 | No new sound files: reuse the crowbar sound, `MaintenancePanel.PanelSoundId` and the item sounds | taste | |
| 49 | `FixtureEmergencyCell` (a light fixture's own small cell) is unchanged | SS3D | it is not a power cell item |
| 50 | ENG17 is its own catalog row: the swap and charger are not ENG6's frame and electronics replacement | taste | OQ 10; /tg/ keeps them apart (`apc_tool_act.dm` vs `apc_construction.dm`) |

## Phases

Commits are checkpoints on one branch, in this order. Blind work comes first so the rig visit is one batch. The branch is not playable between commits 1 and 4, because an APC with no slot is a dead APC; do not open the PR before the rig batch.

### Blind (EditMode, no running game)

1. **`charge-store`, `apc-facade`, `grid-recharge`** (one commit, `Protocol-Bump: yes`). `IChargeStore`, `PowerCellItem`, the facade, the pass-2 refill, grid-only allocation, the snapshot field and its tests.
2. **`cover-and-slot`** (`Protocol-Bump: yes`, `Version-Bump: minor`). The cover, the four interactions, the broken-APC rule and the gate function.
3. **`charger`** (`Protocol-Bump: yes`, `Version-Bump: minor`). Droppable (owner question 6); dropping it removes the charger checks below and leaves the prefab inert as it is today.
4. **`docs`**. The ENG17 row, the plan link, the engineering-tools PR 4 split, the regenerated roadmap and art wishlist. After the build ships, the electricity system map and ENG17's status go through `update-system-docs`.

EditMode tests, named:

- `ChargeStoreTests`: cell math through `PowerStorageMath`, the Infinite cell, the byte rounding.
- `ApcCellFacadeTests`: `Channels` None when empty, `ApcBatteryState.Missing`, the snapshot round trip with `CellPresent` (in `MachineInterfaceSnapshotTests`), `ApcStatusDeriver` for the missing cell, no re-registration on teardown.
- `AreaApcPowerDistributionTests` (extended): grid-only consumers fund only from grid left after regular loads; **grid short with the cell full gives the charger nothing and does not draw the cell for it**.
- `ApcCellRechargeTests` (new fixture, two APCs on one circuit): first-come order, the per-cell cap, SMES output left alone, the surplus falls by exactly the charge.
- `ApcCellInteractionTests`: the pure gate function over `Hand.CanUse(...)` and a `HealthSnapshot` with `CanUseArms = false`, trait filter, double insert refused, crowbar gate, broken APC forces the cover open.
- `PowerCellChargerTests`: refusals, the three `isIdle` edges, a full cell goes idle, the Admin cell is ignored.
- `PowerLossLightingTests` (extended): no Inactive write at spawn for a cell-less APC, then the cell registers.

### Rig (the owner's machine, one batch)

5. **`prefab-recipes`**: `ApcPrefabSetup` (slot, starting cell, cover, old fields removed), a new recipe for `PowerCell` and the `PowerCellAdmin` variant, a recipe for `PowerCellCharger`, all run through the aggregator "SS3D/Electricity/Run Content Prefab Recipes"; the recipe rebuilds each NetworkObject behaviour list. No hand-edited YAML. `Assets/DefaultPrefabObjects.asset` changes only when a new networked prefab is added and this plan adds none, so leave it out, as `EngineeringBorg.prefab` is.
6. **`playmode-scenarios`**, **`mppm-checks`**, **`panel-visual`**, **`map-edits`** as in the todos.

## Done when

| # | Check | Lane | Tier | Todos |
|---|---|---|---|---|
| 1 | Cell math: discharge and charge rates, the Infinite cell never drains, the byte is 0 only at 0 | blind | EditMode | `charge-store` |
| 2 | A fresh round starts every APC with a full cell and its room lit | rig | PlayMode (an added assertion in the electricity scenarios) | `prefab-recipes`, `apc-facade` |
| 3 | The panel shows "No power cell installed." and an empty bar when the slot is empty | blind, rig | EditMode snapshot round trip, then `visual` capture | `apc-facade`, `panel-visual` |
| 4 | Pry the cover with a crowbar (2 s, cancelled by moving), take the cell: the room goes Dark; insert it: the lights return | rig | PlayMode | `cover-and-slot`, `playmode-scenarios` |
| 5 | A shot-up APC stays on its wall and its cell can be taken; a blown-off APC takes its cell with it and the fixtures fall back to their own cells | rig | PlayMode (`PowerLossScenarios`) | `cover-and-slot`, `playmode-scenarios` |
| 6 | The APC refills from producer surplus, first-come under a short surplus, never from SMES output | blind | EditMode (`ApcCellRechargeTests`) | `grid-recharge` |
| 7 | A grid-only charger gets nothing when the grid is short, and does not draw the APC's cell | blind | EditMode (`AreaApcPowerDistributionTests`) | `grid-recharge`, `charger` |
| 8 | The swap loop: take a part-drained cell from an APC, charge it in the charger, put it back, and the APC recovers | rig | PlayMode, with a test hook that sets a cell's charge | `charger`, `playmode-scenarios` |
| 9 | A dead, knocked-down or staggered actor cannot pry, close, take or insert | blind, rig | EditMode for dead and knocked down; PlayMode for staggered | `cover-and-slot`, `playmode-scenarios` |
| 10 | A remote client sees the cover state, the slot contents, the examine line and the panel's No-cell state, and its log stays clean across a wall blast and a Map Editor erase with a cell inside | rig | MPPM | `mppm-checks` |
| 11 | The default map has the charger and a spare cell in Engineering | rig | map validation, then the Test Runner's map tests | `map-edits` |

The charger is reachable by hand-play after a long outage; the test hook only saves the wait, so no hand test is listed.

## Implementation notes

The blind phases shipped as three code commits and a docs commit; where they differ from the plan above:

- **No `ContainerStartingContents`.** The component this plan leaned on (decisions 25 and 44) exists only on the survival-box branch, not on `develop`. `ApcController` spawns its own starting cell instead: `_startingCell` is the `PowerCell` prefab, and `PackStartingCell()` runs in `OnStartServer` before the APC registers. If the survival branch lands first, swap it for `ContainerStartingContents` and drop the field.
- **No Filter asset.** The slot has no `Filter`; the insert interaction accepts only an item with a `PowerCellItem` component (decisions 20 and 26). The `Powercell` trait asset stays unused.
- **The charger takes a cell without power (owner, 2026-12-12).** Decision 32's "Equipment channel off" refusal was built, tried in-game and removed: the cell goes in either way and charges once the grid funds the charger. It still refuses when broken or occupied.
- **A visible cell (owner, 2026-12-12).** The charger's slot is no longer hidden, and its model's leads show while a cell is in.
- **Cells and megacells (owner, 2026-12-12).** Decision 3 (one cell kind, 5 kWh) and "cell tiers" being out of scope no longer hold: the owner asked for /tg/'s split and capacities. An APC starts with an upgraded megacell (2.5 MJ) and takes either size; the charger takes only cells, at /tg/'s 2.5 kW. So an engineer no longer charges a drained APC cell on the charger: the APC refills its own. Nothing draws from a cell yet.
- **/tg/ parity on a draining cell (owner, 2026-12-12).** Replaces decision 9 and the Emergency-on-cell lighting. SMES output refills APC cells, in /tg/'s stages; a room on its cell stays white; the APC cuts Equipment below 30%, Lighting below 15% and everything at empty.
- **The rest of the small parity items (owner, 2026-12-12).** APC channels are Off / On / Auto under a main breaker and a charge switch, the starting cell is at 90%, fixture batteries last 10 minutes, lights and airlocks draw /tg/'s watts, and the SMES goes to 200 kW. What /tg/ still does differently is in [power-tg-parity.plan.md](power-tg-parity.plan.md).
- **The SMES is built from megacells (owner, 2026-12-12).** Not in the plan. Five high-capacity megacells, 50 MJ, as /tg/'s; before, it held a fixed 100 kWh. Upgrading and taking it apart are left out: /tg/ does them with a part exchanger or by rebuilding the machine.
- **Grid-only funding has a float slack.** In game an idle charger read unpowered: the grid left after the regular loads landed a hair under its 0.01 kW.
- **Unpowered panels go dark (owner, 2026-12-12).** Not in the plan: after trying the swap, the owner asked for panels to turn off without power. `MachineInterfaceBehaviour.ScreenPowered` covers every machine panel ([machine-interface](../architecture/systems/machine-interface.md)), so decision 38's "NO POWER CELL" reading is now behind a dark screen on a cell-less APC.
- **The cover lives in `Systems/Electricity/`.** It first sat in `UI/MachineInterface/` to reach `ApcController`; review moved it out (TECH_DEBT §1.24), giving it its own `_cellSlot` reference and a direct read of `BreakableDevice`. `ApcInterfaceSnapshot.CellPresent` was dropped from the wire in the same pass: `ApcBatteryState.Missing` already carries it.
- **Interaction targets need `IGameObjectProvider`.** `ApcCover` and `PowerCellCharger` first shipped as plain `IInteractionTarget`s; `InteractionExtensions.RangeCheck` reads the target's GameObject through `IGameObjectProvider`, found none and refused every interaction. EditMode could not see it (the unit tests call the pure gates); the PlayMode scenarios did.
- **Scenario coverage.** `PowerCellScenarios` runs the swap loop (a real 2 s pry, take, the room losing its APC lighting, insert, a second cell refused, close), the starting cell, a shot-up APC offering its cell, a blown-off wall deleting it, and the charger taking a cell with its channel off, showing it, and filling it from the grid once the channel is back. The staggered refusal and the `PowerLossLightingTests` spawn-order test the plan listed are not written; the dead and downed cases are in `ApcCellInteractionTests` through the pure gates.
- **Not done: the map edits.** No map places a charger or a spare cell yet (todo `map-edits`, check 11).
- **Remote client.** `mppm:apc-cell` covered the pry, the take, the room, a rejoin and the insert until it was removed (2026-12-19). The examine line, the panel's reading, and a wall blast or Map Editor erase with a cell inside are not covered (check 10).
- **Pure gates.** `PowerCellRules` holds every gate as a function of plain booleans, so EditMode tests the dead, downed and staggered cases without a spawned actor; PlayMode still owns the staggered check.

## Risks

1. **A wall mount holds a networked item for the first time.** `AttachedContainer.OnDestroyed` returns unless `IsServerInitialized`, and electricity.md records that FishNet clears `IsServer` during despawn, so the purge may be skipped and the cell despawned as a nested NetworkObject with the APC. The cell is gone either way. Early sign: a remote client's error log during `BlownWall_TakesTheApc` or a Map Editor erase (check 10), and a `PowerCellItem` count that does not fall by one.
2. **Round-start order.** The APC waits for its starting cell before registering; a gap would show as a dark room for one frame or an Inactive write at spawn. Early sign: the extended `PowerLossLightingTests`.
3. **The branch is unplayable until the rig batch.** Any PlayMode or scenario run before `prefab-recipes` sees dead APCs. Early sign: every electricity scenario failing together.
4. **The importer maps the SS13 `CellCharger` to a `PowerCell` item** (`Tools/map_import/classic_ministation.py:68`). Re-running it would also throw away the map's later edits. This plan does not touch the importer; do not run it. Early sign: a diff in `classic-ministation.json` that the Map Editor did not write.
5. **Working-tree leftovers.** `DefaultPrefabObjects.asset`, `EngineeringBorg.prefab`, `HudOverlayPanelSettings.asset` and `Assets/Settings/*` are modified on the planning checkout. Stage by explicit path. Early sign: any of them in `git diff --cached`.
