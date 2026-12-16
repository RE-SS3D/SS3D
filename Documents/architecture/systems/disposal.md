> Code paths: Assets/Scripts/SS3D/Systems/Furniture/Disposal/, Assets/Scripts/SS3D/Systems/Furniture/DisposalBin.cs, DisposalOutlet.cs, Assets/Scripts/SS3D/Systems/Tile/Connections/Disposal*
> Entry points: DisposalSubSystem, DisposalUnit, DisposalBin, DisposalOutlet, DisposalPipeConnectivity
> Status: partial
> Verified: c060fffdb — 2026-12-16

# Disposal

## Overview

Server-authoritative disposal network for items and bodies. Pipe segments on `TileLayer.Disposal` form BFS-connected components. A **unit** holds what is put in it, pumps itself up with air from its tile and flushes the lot into the pipes, where each thing travels as a capsule to a tagged outlet, the main outlet, or the pipe's open end. A body inside a unit or the pipes is **stowed**: hidden, out of reach, carried where the server says. Player pipe recipes, sorting junctions and Cargo export are deferred.

## Start here

- `Systems/Furniture/Disposal/DisposalUnit.cs` — the unit: contents, riders, insert / eject / catch, flush, replicated state, examine
- `Disposal/DisposalUnitRules.cs` — pump, handle, auto flush and flush timing as plain C#; numbers live here
- `Disposal/DisposalSubSystem.cs` — topology owner (`IWorldReady`), capsule tick, `ServerFlush` / `ServerLetOut`, the replicated ride list, rider struggle RPC
- `Disposal/DisposalRide.cs` (`DisposalStow : IBodyStow`) with `Entities/Humanoid/Body/StowRegistry.cs` — what being inside does to a body
- `Disposal/DisposalPipeConnectivity.cs` — BFS walk, `TryFindRoute`, `TryFindOpenEnd`
- `Disposal/DisposalStuffInteraction.cs`, `DisposalDropInInteraction.cs`, `DisposalMouth.cs` (thrown items), `TrashBag.cs`
- `Disposal/DisposalUnitLampView.cs`, `DisposalEffects.cs` (sounds, tossing), `DisposalTileAir.cs` (room air, booked to `MatterAccount.Disposal`)
- `Furniture/DisposalBin.cs` — the pipe terminal and interaction target on the unit prefab; `DisposalOutlet.cs` — buzz, then throws arrivals out
- Window: `UI/MachineInterface/DisposalUnitInterfaceController.cs` ([machine-interface](machine-interface.md))
- Recipe: `Systems/Inventory/Containers/Editor/DisposalUnitPrefabSetup.cs` (unit components, Trash Bag item)

## Extension points

- New outlet destinations: place `DisposalOutlet` with `TargetDepartment` set over a pipe on the network.
- Something that takes a shoved body: implement `IShoveReceiver`. Something an item can be dragged onto off the HUD: `IItemDropReceiver`.
- Something else that holds bodies out of sight: implement `IBodyStow` and register it with `StowRegistry`.
- Cargo hook: implement `IDisposalSweepable` on the main outlet (or sibling); no appraisal yet.

## Pitfalls

- **Do not poll `CurrentMap != null` for network rebuild.** Await `TileMapLoaded`, rebuild, notify `DisposalReady` (epoch reset re-inits).
- **A unit without `DisposalSubSystem` never starts:** `DisposalUnit.Update` waits for `IsReady`. The subsystem lives on `NetworkSystemsHub` (spawned Online), not Game.unity.
- **Bin or outlet never joins the network:** a terminal placed after its pipes only registers because `DisposalPipeObserver` also rebuilds on `FurnitureBase`/`FurnitureTop` place/clear. `ServerFlush` rebuilds round the entry too.
- **Chute click drops instead of disposing:** keep `DisposalDropInInteraction.Priority` (40) and the tagger (20) above Drop (5).
- **A stowed body shows, collides or falls through the floor:** hiding goes through `RendererHiding.Reason.Stowed` (writing `forceRenderingOff` directly is an analyzer error), and whatever moves or ragdolls a body must ask `StowRegistry.IsStowed` first (prediction, the controller, `Ragdoll`, station bounds, wind, breathing).
- **A rider's client fights the server:** the owner predicts its own body, so `DisposalSubSystem.FollowRides` places held bodies from the replicated ride list in `LateUpdate`. A ragdolled rider is left to its own timeline.
- **Items visible mid-pipe:** an item in a pipe has the `Transit` holder, which hides it on every peer, late joiners included. Visible travel through glass sections is later work.
- **A destroyed unit loses its contents:** it must stay on `FurnitureBase`; structural destruction and teardown release container contents there, and `OnStopServer` lets riders out.
- **Outlet arrivals spawn inside the mesh:** arrivals are spat along `transform.forward` by `_spitDistance` (0.85 m), not at the outlet origin.
- **Main-outlet items vanished after grace:** grace and ejection run only when `_spaceEjectionPoint` or an `IDisposalSweepable` is present; otherwise arrivals sit for pickup.
- **Lid/door anim never plays:** controllers need an Idle default. Drive `NetworkAnimator.Play` (`_clientAuthoritative: 0`), not raw `Animator.Play`, if clients should see it.
- **Lids move when nothing flushes:** `DisposalBinFlush` is the unit's only animation, and only a flush starts it (`PlayFlushAnimation`).
- **A test or repro loses a rider mid-pipe:** at `DisposalConstants.TransitSpeed` a short pipe is crossed in a fifth of a second. Step the unit with `ServerAdvance` and act on the capsule in the same frame.
- **A pipe-less unit looks broken:** it starts with its pump off and a flush throws the load straight back. Two of classic-ministation's four units have no pipe under them.
- **`Object.Destroy` on items:** Coimbra forbids it; use FishNet `Despawn` when `ServerManager` exists, else `gameObject.Dispose(true)` (`using Coimbra`).
- **Pipe place/cut in play:** no player recipes yet; clearing a disposal tile is what triggers a sabotage spill.
- **DMM import NRE on disposal pipes:** `DisposalPipeConnectionRule.IsConnected` used `_connector.PlacedObject` before `Setup()`. Use `self.Direction`; the `ConnectionRule` getter calls `Setup()`. Map import defers topology via `BeginDeferredNetworkRebuild` / `EndDeferredNetworkRebuild`.

## Tests

- EditMode: `Disposal/DisposalUnitRulesTests` (charge, flush timing, auto flush, locks), `Disposal/DisposalPipeTests` (split/join, terminal routing, open end, size ceiling, main-outlet grace); `AdjacencyEngineTests` covers the bulk-place connection rule.
- PlayMode: `Scenarios/DisposalUnitScenarios` (category `Disposal`): insert, window, flush to the open end, riding, thrown items, trash bag, HUD drag, destruction.
- Two-player: `mppm:disposal-unit` (`Systems/Testing/DisposalAutomation.cs`).

## Depends on / Used by

- **Depends on:** [tile](tile.md), [inventory](inventory.md) (containers, `Item.SizeClass`, hands), [interactions-framework](interactions-framework.md), [atmospherics](atmospherics.md), [electricity](electricity.md), [machine-interface](machine-interface.md), [entities](entities.md) (body state, ragdoll, shove), [examine](examine.md), [id-access](id-access.md) (optional unit lock)
- **Used by:** station maps with disposal furniture; future Cargo export

## Related docs

- Plan: [disposal-unit.plan.md](../../plans/disposal-unit.plan.md)
- Effort: [2026-07_disposal-item-network.md](../../archive/architecture/2026-07_disposal-item-network.md)
- Effort: [2026-07_session-world-lifecycle.md](../../archive/architecture/2026-07_session-world-lifecycle.md)
- Design (read-only): [disposal.md](../../design/disposal.md)
- [INDEX.md](../INDEX.md)
