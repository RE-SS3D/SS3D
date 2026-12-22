> Parent map: [map-editor-creative-hooks.md](map-editor-creative-hooks.md)
> Status: partial
> Verified: 07120be5b — 2026-12-21

# Map Editor — Substances (liquids and gas clouds)

## Overview

The **Substances** palette tab ([creative-mode.md](../../design/creative-mode.md) §2, owner 2026-12-20) holds what fills a tile rather than standing on it: **Liquids** (balls of liquid), **Gases** (clouds of gas) and **Starting Air** (gas markers, mapped in the parent under Starting Air). Liquids moved here from Upper and Starting Air from Scripts, each keeping its `MapEditorSubcategory` number (109, 402); Gases is 500. Balls and clouds float over their tile while the editor's pause holds and go into the round when it lifts ([map-editor-systems-views](map-editor-systems-views.md), Pause and step): on closing the editor, Resume or Step. In a round nobody paused, as on a sandbox server, they go when anyone closes the editor. One that went stays part of the map: its tab shows it faint, where it can be erased, added to or picked with Dropper, and it doesn't go again in that round.

## Start here

Shared by Liquids and Gases:

- `MapEditorSubstances.cs`: `IMapEditorAmounts` (the view model's `LiquidLitres` and `GasMoles`, which `IMapEditorHost.Amounts` hands the hologram manager), the 1 to 1000 range and its steps (`Round`, `Scrolled`: 1, 5, 10 or 50 with the size; moles go by `MapEditorLiquids`' numbers), the edits a key or a delete scope makes (`TryPlace`, `Clears`, `TryClear`, `HasAt`), and `Bind` / `Unbind`, which `MapEditorSubSystem` calls on awake and destroy on every peer: they tell the liquids and gases which tab this client has open and whether anyone edits, and begin the gas clouds' `Gases/MapEditorGasSession` (in `SubSystems` and `SessionScope`), which `Unbind` disposes
- `MapEditorSubstanceTab.cs`, derived by `Liquids/MapEditorLiquidTab.cs` and `Gases/MapEditorGasTab.cs`, both reached through `MapEditorSubstanceTabs.cs` (the hub's `Substances`): a pick opens the amount popover, the cursor label, the tile readout (`WithTile`, reworded on a new tile or every quarter second), the wheel over the map (`Scroll`, called by the session's zoom; ten steps with Shift), and Dropper (`TryCopy`: the main substance and its amount)
- `UI/MapEditorSubstanceForm.cs`: the amount popover (litres or moles on one ratio slider, `MapEditorSliderRow`), titled Liquid or Gas by `MapEditorPopoverTitles`. `IsStale` closes it, and Starting Air's marker form, off their sub-tab; the sub-tab it was built for is the view model's `SubstancePopoverFor`
- Delete: `MapEditorDeleteScope.Liquid` and `GasCloud` take the held amount away, not the tile (`ConstructionHologramManager` → `MapEditorSubstances.TryClear`)

Liquids (**Substances → Liquids**, owner 2026-12-11):

- Catalog: `liquid:{reagentId}` (`Liquids/MapEditorLiquidCatalog.cs`). The entries are the running station's liquid reagents, those with floor colours of their own first, so the tab is empty outside play. A ball is drawn bigger with its litres, ever more slowly past about 25 L, and never wider than its tile
- Readout: `IMapEditorLiquids.DescribeTile` → `FloorLiquidReadout`: the ball, the pool on its floor with each liquid's litres, most first, and its depth, then its prints, drips and film
- One ball a tile. Placing on a ball adds to it and mixes, up to 1000 L. A tile with no floor takes none
- Commands: `PlaceLiquid`, `ClearLiquid` (`Liquids/LiquidCommands.cs`). Undoing a place takes out only what it put in; what has spilled stays on the floor for the round. `ClearLiquid` takes the held litres away (`Litres`; any other number means all): out of the ball what still floats first (it shrinks in its shares), then the rest off the floor (`IMapEditorLiquids.ServerTakeFromFloor`, a scoop). A ball that fell gives up the litres along with its floor and stays fallen. Litres enough for all the floor holds wipe it (`ServerWipeFloor`: pool, prints, drips and a gib's splats), so Delete is offered over any wet tile (`MapEditorLiquidCatalog.HasLiquidAt`). Its undo puts the ball back and pours back what came off the floor (`ServerRestoreFloor`); prints, drips and splats don't come back
- Persist: `LiquidPersistenceContributor` (`liquids`, load order 116). A round that starts on the map spills them in its first step; a map loaded with the editor open floats them
- The tile layer reaches liquids through `IMapEditorLiquids` (`MapEditorLiquids.Current`), which `FloorLiquidSubSystem` implements. The balls themselves: [liquids](liquids.md), Floating balls

Gases (**Substances → Gases**, owner 2026-12-20):

- Catalog: `gas-cloud:{reagentId}` (`Gases/MapEditorGasCatalog.cs`), atmos's gases in slot order (`ReagentRegistry.Gases`), empty outside play
- Server: `Gases/MapEditorGasClouds.cs` (`IMapEditorGases`, `MapEditorGases.Current`, read from the session) over the pure `MapEditorGasCloudStore`: one cloud a tile, gas ids and moles, and how much of each has been let go (`Released`, not saved). Up to 1000 mol a cloud; it needs a plenum under it
- Letting go: each gas's floating moles go into the tile's cell through the ledger, `AtmosLedgerSite.GiveGasNow` at 20 °C on `MatterAccount.Admin` (matter-model Decision 72). The clouds are a simulation the editor's pause holds (`ISystemsViewSimulation`, listed in `MapEditorSystemsViewServer.Simulations`, told of a close by `EditorOpenChanged`). Those of a map that loads with nobody editing go on the first atmos tick after `IsReady`, so after starting air has filled the rooms, and nobody is sent them before
- Clients: FishNet broadcasts, not RPCs (`MapEditorSubSystem` is at its size cap). `MapEditorGasCloudsMessage` carries the changed tiles with reagent registry indices; a client asks for all of them (`MapEditorGasCloudsRequest`) when it joins or reconnects (its hub's awake, or `ClientManager.OnAuthenticated` if the hub is there first, as on a host) and when it opens its editor (`ClientEditorOpened`). The server answers each connection at most every 2 s. `MapEditorGasCloudView`, one a session, keeps them and draws `MapEditorGasCloudObject`; a whole list drops the clouds it leaves out and keeps the rest as drawn. Their puffs are the view's `MapEditorGasCloudShape`, whose material goes with it and which the placement ghost (`ConstructionMarkerGhost`) shares
- Commands: `PlaceGasCloud`, `ClearGasCloud` (`Gases/GasCloudCommands.cs`, DTO `Moles`). Undoing a place takes back what it added. A clear takes the held moles in the mix's shares (any other number means all); its undo puts the cloud back. Gas already let go stays in the air for the round
- Persist: `GasCloudPersistenceContributor` (`gas-clouds`, load order 117): each cloud's tile, gas ids and moles. A gas this build lacks is listed with the skipped objects. A file from before has none
- The code lives in `Tile/MapEditor/Gases/`: the tile layer already depends on Atmospherics and Substances, while Substances may not depend on either (`SystemsFolderCycleTests`)

Both: `MoveCells` carries the balls and clouds on its cells (`CellMarkers`), and one that moved goes again where it landed. Clear Cells and the Room tool leave them where they are.

## Extension points

- **Another substance:** a key catalog, a tab deriving `MapEditorSubstanceTab` added to `MapEditorSubstanceTabs`, a Substances row in `MapEditorSubTabs` with its own `MapEditorDeleteScope`, the key and scope in `MapEditorSubstances`' edits, command kinds at the end of `MapEditorCommandKind` (accepted in `MapEditorCommandFactory.IsClientKind`, validated in `TryCreatePlaceCommands`), and its amount on `IMapEditorAmounts` if its unit differs

## Pitfalls

- **Scripts markers follow two tabs:** Starting Air's pins draw under the Scripts layer, which `MapEditorViewModel.UpdateCategoryTool` shows on the Scripts tab and on Substances → Starting Air. A layer-visibility change that keys on the mode alone hides the pins on their own tab.
- **No statics for a session's clouds:** new mutable statics are a compile error (SS3D0013, [analyzer-gate](analyzer-gate.md)). The gases, what a client knows and draws of them, and their puffs' material live on `MapEditorGasSession`, in `SubSystems` while the editor exists; `MapEditorGases` only reads it. Tests begin a session over a fake.
- **`SubSystems` forgets, it doesn't dispose:** so the session is `ISessionScoped` too, and one the hub left behind is disposed when `SessionScope` resets (a leak in the report, as `Unbind` should have done it). End it with `Dispose`, never `SubSystems.Unregister` alone, or it keeps its broadcasts and its atmos subscription.
- **No broadcast before the client is let in:** FishNet kicks a client whose broadcast arrives before it is authenticated, and a host's hub may wake in between. `MapEditorGasClouds.AskForAll` checks `IsAuthenticated`, not `Started`.
- **One tint write for coloured glyphs:** a gas's colour comes from the registry, so no USS class can hold it, and `MapEditorEntryVisuals.cs` is grandfathered under SS3D0014, so the Growth check fails on a new inline colour there. Starting Air's pins and the Gases clouds share `StyleGlyph`.
- **Released clouds hide by GameObject, not renderer:** `Renderer.enabled` is a single-writer member (SS3D0009, [analyzer-gate](analyzer-gate.md)), so `MapEditorGasCloudObject` toggles its puffs with `SetActive`.

## Tests

- `MapEditorLiquidTests`: adding to a ball and undoing it, a full ball, erase and undo, erasing wipes the floor (alone, and under a ball) and undo pours it back, undo after a fall, only what was added falling again, the save round trip, refused requests, the tab's entries, and what clients are sent.
- `MapEditorGasCloudTests`: adding to a cloud and undoing it, a full cloud, erasing in shares and all of it, letting go once and keeping the cloud, gas added after, the save round trip, refused requests, the tab's entries, the Substances row order, Starting Air showing the Scripts pins, the amount popover's title and closing, including going from Liquids to Gases, a session's end disposing the gases, and a whole list replacing what a client knew.
- `MapEditorPausedEditScenarios` (PlayMode): on a live host, opening the editor asks for the clouds and brings back what the client missed. `SessionScopeScenarios` fails if Leave finds a gas session the hub didn't dispose.

## Depends on / Used by

- **Depends on:** [atmospherics](atmospherics.md) (ledger site, `AtmosSubSystem.Channel`, `IsReady`), [substances](substances.md) (reagent registry), [liquids](liquids.md) (the balls), [map-editor-systems-views](map-editor-systems-views.md) (the pause)
- **Used by:** [tile](tile.md) (the hub, the hologram manager, cell moves), [persistence](persistence.md) (both contributors)

## Related docs

- Parent: [map-editor-creative-hooks](map-editor-creative-hooks.md)
- Design (read-only): [creative-mode.md](../../design/creative-mode.md) §2
