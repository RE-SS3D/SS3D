> Code paths: Assets/Scripts/SS3D/Systems/Furniture/Disposal/, Assets/Scripts/SS3D/Systems/Furniture/DisposalBin.cs, DisposalOutlet.cs, Assets/Scripts/SS3D/Systems/Tile/Connections/Disposal*
> Entry points: DisposalSubSystem, DisposalPipeAdjacencyConnector, DisposalPipeRouting, DisposalUnit, DisposalOutlet, Parcel
> Status: partial
> Verified: c060fffdb — 2026-12-16

# Disposal

## Overview

Server-authoritative disposal pipes for items and bodies, playing as /tg/'s. A **unit** holds what is put in it, pumps itself up with air from its tile and flushes the lot into the pipes as one load (a **capsule**). The capsule moves tile by tile and each piece of pipe says where it goes next; there is no network object and no planned route. A body inside a unit or the pipes is **stowed**: hidden, out of reach, carried where the server says. Player pipe construction, the delivery chute and emag are deferred.

## Start here

- `Systems/Furniture/Disposal/DisposalPipeRouting.cs` — the piece kinds, which ways each is open and where it sends a load, as plain C#
- `Tile/Connections/DisposalPipeAdjacencyConnector.cs` — a placed piece: kind, ends, sort filter, mesh; how a segment shapes itself; saved setup `disposal.pipe`
- `Disposal/DisposalSubSystem.cs` — capsule tick, `ServerFlush` / `ServerLetOut`, the replicated ride list, rider struggle RPC
- `Disposal/DisposalUnit.cs` — the unit: contents, riders, insert / eject / catch / dump, flush, power (unpowered: no pump, dark window and lamps), replicated state, examine; `DisposalUnitRules.cs` holds the pump, handle and timing numbers
- `Furniture/DisposalOutlet.cs` — buzz, then throws arrivals out; multitool throw setting (`disposal.outlet`)
- `Disposal/Parcel.cs`, `PackageWrapper.cs`, `DestinationTagger.cs`, `DisposalDestination.cs` — wrapping and tags
- `Disposal/DisposalRide.cs` (`DisposalStow : IBodyStow`) with `Entities/Humanoid/Body/StowRegistry.cs` — what being inside does to a body; `Entities/Humanoid/StowedStep.cs` is the movement step's part ([body network](body-network.md))
- `Disposal/DisposalStuffInteraction.cs`, `DisposalDropInInteraction.cs`, `DisposalMouth.cs` (thrown items), `TrashBag.cs`
- `Disposal/DisposalUnitLampView.cs`, `DisposalEffects.cs` (sounds, tossing), `DisposalTileAir.cs` (room air, booked to `MatterAccount.Disposal`)
- `Furniture/DisposalBin.cs` — the unit prefab's size ceiling, access lock and animation
- Windows: `UI/MachineInterface/DisposalUnitInterfaceController.cs`, `DestinationTaggerInterfaceController.cs` ([machine-interface](machine-interface.md))
- Recipes, in `Systems/Inventory/Containers/Editor/`: `DisposalUnitPrefabSetup` (unit, Trash Bag), `DisposalPipePrefabSetup` (junction and sorting pieces), `DisposalParcelPrefabSetup` (wrapper, parcels, tagger; art borrowed from the survival box, toilet paper roll and hand labeler)
- DMM import: `Tile/MapImport/MapImportDisposalResolver.cs`

## Extension points

- A new piece of pipe: a `DisposalPipeKind`, its ends and exit in `DisposalPipeRouting`, a prefab from `DisposalPipePrefabSetup`.
- A new tag destination: append to `DisposalDestination` (numbers are saved and sent; never reorder; a sort filter is one bit each of a `long`).
- Something else that takes a load: implement `IDisposalElement`; a trunk forms under it and `DisposalSubSystem.Deliver` decides what it does.
- Something that takes a shoved body: implement `IShoveReceiver`. Something an item can be dragged onto off the HUD: `IItemDropReceiver`.
- Something else that holds bodies out of sight: implement `IBodyStow` and register it with `StowRegistry`.

## Pitfalls

- **A pipe laid beside another's open end joins it:** a new segment joins what points at it, then pieces with a spare end, and keeps those two ends. A stored `ends` mask wins over the neighbours, so hand-edited map setup must be open from both sides or nothing passes. A segment with an end to spare also turns it toward a pipe that points at it, so a trunk's spare end in hand-edited setup points at an empty tile.
- **Maps saved before schema 6** have no stored ends: a segment keeps two ends of a three-way join, and a unit or outlet partway along a run is off the pipe. Nothing migrates them; re-lay those places in the editor.
- **A junction drawn wrong still routes right:** its mesh is fixed and only the root turns (`UpdateMeshAndDirection` knows which way each mesh's arrow was drawn). Check a new mesh by rendering it.
- **Nothing flows after a map load:** a trunk exists only under an `IDisposalElement` with at most one side joined. `DisposalUnit.Update` also waits for `DisposalSubSystem.IsReady`; the subsystem lives on `NetworkSystemsHub` (spawned Online), not Game.unity.
- **Examine reads wrong for a remote player:** examine lines are built on each client, so whatever they read (a parcel's tag, a tagger's and an outlet's setting) needs a `SyncVar`.
- **A stowed body shows, collides or falls through the floor:** hiding goes through `RendererHiding.Reason.Stowed` (writing `forceRenderingOff` directly is an analyzer error), and whatever moves or ragdolls a body must ask `StowRegistry.IsStowed` first (the movement step, its controller, `Ragdoll`, station bounds, wind, breathing).
- **Never write a stowed body's root from a subsystem:** the movement step is its one writer (TECH_DEBT §1.40). The owner and the server each take `IBodyStow.Position` in their own step; watchers take the server's root from the body timeline; a lying rider's hips are moved by `StowRegistry.Carry`.
- **A late joiner sees a rider's worn or held items floating:** items can be placed after the stow is heard, so `StowRegistry.Refresh` hides newcomers every frame.
- **A rider stays in the pipes for good:** anything holding a load must let it out when it goes: the unit in `OnStopServer`, the outlet in `OnStopServer`.
- **Items visible mid-pipe:** an item in a pipe has the `Transit` holder, which hides it on every peer, late joiners included. Visible travel through glass sections is later work.
- **A destroyed unit loses its contents:** it must stay on `FurnitureBase`; structural destruction and teardown release container contents there, and `OnStopServer` lets riders out.
- **Outlet arrivals spawn inside the mesh:** they are thrown from `MouthDistance` along `transform.forward`, not from the outlet origin.
- **Lid/door anim never plays:** controllers need an Idle default. Drive `NetworkAnimator.Play` (`_clientAuthoritative: 0`), not raw `Animator.Play`, if clients should see it. The unit's lids move for a flush and nothing else.
- **A test or repro loses a rider mid-pipe:** at `DisposalConstants.TransitSpeed` a short pipe is crossed in a fifth of a second. Step the unit with `ServerAdvance` and act on the capsule in the same frame.
- **A pipe-less unit looks broken:** it starts with its pump off and a flush throws the load straight back. Two of classic-ministation's units have no pipe under them.
- **`Object.Destroy` on items:** Coimbra forbids it; use `Item.Delete`, or `gameObject.Dispose(true)` (`using Coimbra`).

## Tests

- EditMode: `Disposal/DisposalUnitRulesTests` (charge, flush timing, auto flush, power, locks), `Disposal/StowRegistryTests` (what a stowed body loses and gets back), `Disposal/DisposalUnitPanelTests` (window snapshot and mapper), `Disposal/DisposalPipeTests` (routing by piece, corners, trunks, saved setup, DMM resolver, size ceiling, sort filter, tagger and outlet settings, and every piped unit of the two shipped stations reaching an outlet); `AdjacencyEngineTests` covers bulk placing.
- PlayMode: `Scenarios/DisposalUnitScenarios` (category `Disposal`): insert, window, flush to the open end, riding, thrown items, trash bag, HUD drag, destruction.
- Two-player: `mppm:disposal-unit` (`Systems/Testing/DisposalAutomation.cs`).
- Not covered: wrapping, tagging, unwrapping, sorting a live load, the tagger window, the outlet's throw setting.

## Depends on / Used by

- **Depends on:** [tile](tile.md), [inventory](inventory.md) (containers, `Item.SizeClass`, hands), [interactions-framework](interactions-framework.md), [atmospherics](atmospherics.md), [electricity](electricity.md), [machine-interface](machine-interface.md), [entities](entities.md) (body state, ragdoll, shove), [examine](examine.md), [persistence](persistence.md) (pipe, outlet and parcel setup), [id-access](id-access.md) (optional unit lock)
- **Used by:** station maps with disposal furniture

## Related docs

- Plans: [disposal-parity.plan.md](../../plans/disposal-parity.plan.md) (what is still missing against /tg/), [disposal-unit.plan.md](../../plans/disposal-unit.plan.md)
- Effort: [2026-07_disposal-item-network.md](../../archive/architecture/2026-07_disposal-item-network.md)
- Effort: [2026-07_session-world-lifecycle.md](../../archive/architecture/2026-07_session-world-lifecycle.md)
- Design (read-only): [disposal.md](../../design/disposal.md)
- [INDEX.md](../INDEX.md)
