> Code paths: Assets/Scripts/SS3D/Systems/Cargo/, Assets/Scripts/SS3D/UI/MachineInterface/CargoConsole*, Assets/Content/Data/Cargo/
> Entry points: CargoConsoleController, CargoLedger, SupplyCatalog, SupplyCrate, CargoPad
> Status: partial
> Verified: 373ae6d08 — 2026-11-28

# Cargo

## Overview

The first pass of [cargo.md](../../design/cargo.md) (§2–§5):
- **Ordering:** a supply ordering console sells catalog packs against one shared station budget. Orders over the approval threshold wait for a Command ID at the console.
- **Ledger:** every credit that moves is a ledger line, including the periodic stipend.
- **Delivery:** approved orders arrive after a delay as a crate on the nearest cargo pad. The crate is a heavy item whose manifest shows on examine. It opens with a crowbar, or with an ID for a locked pack.

Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md). Exports, the cargo shuttle and PDA chips are later passes.

## Start here

- `Assets/Scripts/SS3D/Systems/Cargo/CargoLedger.cs`: the rules, plain C#.
  - Covers the budget, orders (Pending → Approved → Delivered, or Denied), ledger lines and stipends.
  - One `Shared` instance per server, reset when the round id changes.
  - `Tick(roundSeconds)` posts due stipends and returns orders due on the pad.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCatalog.cs` and `SupplyPack.cs`: the catalog asset. It holds the packs, starting budget, approval threshold, approval access, stipend and delivery delay.
- `Assets/Content/Data/Cargo/SupplyCatalog.asset`: the shipped catalog (12 packs). Balancing data: edit the asset. `SupplyCatalogSetup.Reseed()` rebuilds it from code.
- `Assets/Scripts/SS3D/UI/MachineInterface/CargoConsoleController.cs`: the console (machine interface).
  - Control ids: `Order` (pack index), `Approve` / `Deny` (order id).
  - Approval checks the actor's ID with `IdAccessSubSystem.CheckAccess`.
  - Its server `Update` ticks the ledger and spawns due crates.
  - A pending order is announced on the Supply channel (`CommsSubSystem.SendDeviceRadio`).
- `CargoConsoleSnapshot` / `Serializer` / `SnapshotMapper` / `ViewModel` and `Bindings/CargoConsoleBinder.cs`; `Templates/CargoConsoleInterface.uxml/.uss`: the panel, with Catalog, Orders and Ledger tabs.
- `Assets/Scripts/SS3D/Systems/Cargo/SupplyCrate.cs`: the crate.
  - A heavy `Item` with storage, gated by `IStorageAccessGate` until it's opened.
  - Interactions: Pry open (crowbar, 3 s), Unlock (ID with the pack's access), Close (re-locks a locked crate).
  - Manifest and state on examine (`ExamineCargoKeys`).
- `Assets/Scripts/SS3D/Systems/Cargo/CargoPad.cs`: the delivery point. The console uses the nearest pad, else the tile in front of it.
- Recipes: `Assets/Scripts/SS3D/Systems/Cargo/Editor/CargoContentPrefabRecipes.cs` (**SS3D → Cargo → Run Content Prefab Recipes**, batch `RunAllBatch`). It builds the catalog, crate, pad and console prefabs, and their item and map-editor registration. Crate art comes from `Tools/export_cargo.py` (SS3D-Art `Crates.blend`). The console is Eiko's retro Cargo Computer (`ClassicComputers.fbx`, exported from `ClassicComputers.blend` by `Tools/export_classic_computers.py`). Its screen plays `Art/Videos/Consoles/ConsoleSupply.webm` through [furniture](furniture.md)'s `MachineScreenVideo`.

## Extension points

- **New packs or prices:** edit `SupplyCatalog.asset`. Every pack's contents must be real items (`SupplyCatalog.Validate`, checked in `CargoScenarios`).
- **A Quartermaster job:** set `SupplyCatalog.ApprovalAccess` to its access.
- **The cargo shuttle:** move `CargoLedger.Shared` and the tick into a `CargoSubSystem`, and have the shuttle take approved orders instead of the pad (cargo.md §6).

## Pitfalls

- **Stipends post when they fall due, not when they're read.** Any call to `Tick(t)` posts every stipend due by `t`, each stamped with its own second. A test that ticks far ahead and then checks the balance gets the stipends too.
- **The ledger keeps the first catalog it saw for a round.** To swap catalogs in a test, call `CargoLedger.Shared.Sync(<other round>, null)` first (`CargoScenarios` does).
- **Shape keys in SS3D-Art parts:** a mesh with shape keys imports into Unity as a `SkinnedMeshRenderer`, and `ImportedItemPrefab.BakeMesh` then finds no `MeshFilter` ("Sequence contains no matching element"). Blender also ignores vertex positions written under shape keys. Both export scripts clear them before baking.
- **Folder cycles:** Cargo must not reference StructuralDamage (it already depends on Furniture and others), nor anything that depends on Cargo. `SystemsFolderCycleTests` ratchets the pair count.

## Tests

- EditMode:
  - `CargoLedgerTests`: threshold, approval and denial, overspending, stipends, round reset, manifest text.
  - `CargoConsoleTests`: serializer round trip and caps, mapper.
- PlayMode `CargoScenarios`:
  - order → crate on the pad → manifest → pry open;
  - over threshold → refused without an ID → approved with a Command ID → delivered.

## Depends on / Used by

- **Depends on:** [machine-interface](machine-interface.md), [id-access](id-access.md), [inventory](inventory.md), [examine](examine.md), [chat-audio-screens](chat-audio-screens.md) (Supply radio), construction (`ConstructionTool` crowbar check), [electricity](electricity.md) (console power).
- **Used by:** nothing yet. The cargo shuttle and exports will be.

## Related docs

- Design (read-only): [cargo.md](../../design/cargo.md)
- Effort: [2026-11_cargo-first-pass](../2026-11_cargo-first-pass.md)
- Milestone: [mvp2-station-round.md](../../milestones/mvp2-station-round.md) S7
